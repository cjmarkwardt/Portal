namespace Markwardt.Portal.Tests;

public sealed class PartUploadsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("parts-").FullName;
    private readonly FakeTime time = new();
    private readonly IPartUploads uploads;
    private readonly string id = new('a', 32);

    public PartUploadsTests()
        => uploads = new IPartUploads.Factory().Create(time);

    public void Dispose()
        => Directory.Delete(folder, true);

    [Fact]
    public async Task PartsArePutTogetherAndHandedOverWhole()
    {
        PartTaken<string> first = await Take(uploads, Part(0, 6), "abc");
        PartTaken<string> last = await Take(uploads, Part(3, 6), "def");

        Assert.Equal((3L, null), (first.Received!.Value, first.Answer));
        Assert.Equal("abcdef", last.Answer);
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task APartThatDoesNotStartWhereTheFileEndsIsToldWhereToGoOnFrom()
    {
        await Take(uploads, Part(0, 6), "abc");

        Assert.Equal(3, (await Take(uploads, Part(0, 6), "abc")).Received);
        Assert.Equal(3, (await Take(uploads, Part(5, 6), "f")).Received);
        Assert.Equal("abcdef", (await Take(uploads, Part(3, 6), "def")).Answer);
    }

    [Fact]
    public async Task APartThatBreaksOffIsNotKept()
    {
        await Take(uploads, Part(0, 9), "abc");
        using MemoryStream shortened = new("de"u8.ToArray());

        await Assert.ThrowsAsync<PartException>(() => uploads.Take(Part(3, 9), shortened, 3, Whole));

        Assert.Equal(3, (await Take(uploads, Part(0, 9), "abc")).Received);
    }

    [Fact]
    public async Task ALostAnswerToTheLastPartIsAnsweredAgainWithoutTakingTheFileTwice()
    {
        int taken = 0;
        Task<string> Count(string path, CancellationToken cancellation)
        {
            taken++;
            return Whole(path, cancellation);
        }

        using MemoryStream first = new("abc"u8.ToArray());
        await uploads.Take(Part(0, 3), first, 3, Count);
        using MemoryStream again = new("abc"u8.ToArray());

        Assert.Equal("abc", (await uploads.Take(Part(0, 3), again, 3, Count)).Answer);
        Assert.Equal(1, taken);
    }

    [Fact]
    public async Task AFileThatIsRefusedOnceWholeIsDropped()
    {
        using MemoryStream content = new("abc"u8.ToArray());

        await Assert.ThrowsAsync<InvalidDataException>(() => uploads.Take<string>(Part(0, 3), content, 3, (_, _) => throw new InvalidDataException()));

        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task TheWholeFileItselfIsHandedOverToBeMoved()
    {
        await Take(uploads, Part(0, 6), "abc");
        ulong number = 0;
        string target = Path.Combine(folder, "taken");
        using MemoryStream content = new("def"u8.ToArray());

        PartTaken<string> taken = await uploads.Take(
            Part(3, 6),
            content,
            3,
            (path, _) =>
            {
                number = UnixFiles.Look(path)!.Number;
                File.Move(path, target);
                return Task.FromResult("moved");
            });

        Assert.Equal("moved", taken.Answer);
        Assert.Equal([target], Directory.GetFiles(folder));
        Assert.Equal((number, "abcdef"), (UnixFiles.Look(target)!.Number, await File.ReadAllTextAsync(target)));
    }

    [Fact]
    public async Task OneWhoseHandingOverIsCancelledIsHandedOverAgain()
    {
        using MemoryStream content = new("abc"u8.ToArray());
        await Assert.ThrowsAsync<OperationCanceledException>(() => uploads.Take<string>(Part(0, 3), content, 3, (_, _) => throw new OperationCanceledException()));

        Assert.Equal("abc", (await Take(uploads, Part(3, 3), "")).Answer);
    }

    [Fact]
    public async Task ASendGoesOnAfterARestart()
    {
        await Take(uploads, Part(0, 6), "abc");
        IPartUploads restarted = new IPartUploads.Factory().Create(time);

        Assert.Equal("abcdef", (await Take(restarted, Part(3, 6), "def")).Answer);
    }

    [Fact]
    public async Task NobodyElseGoesOnWithAnotherSendersFile()
    {
        await Take(uploads, Part(0, 6), "abc");

        Assert.Equal(0, (await Take(uploads, Part(3, 6) with { Owner = "other" }, "def")).Received);
    }

    [Fact]
    public async Task UnfinishedFilesCountAgainstTheAllowanceOfAllWhoShareTheirAddressUntilDropped()
    {
        await Take(uploads, Part(0, 6) with { Also = ["address"], Allowance = 10 }, "abc");
        PartUpload second = Part(0, 6) with { Id = new('b', 32), Owner = "other", Also = ["address"], Allowance = 10 };

        await Assert.ThrowsAsync<PartException>(() => Take(uploads, second, "abc"));
        time.Advance(TimeSpan.FromDays(1.1));

        Assert.Equal(3, (await Take(uploads, second, "abc")).Received);
        Assert.Single(Directory.GetFiles(folder));
    }

    [Fact]
    public async Task WhatWasLeftFromBeforeARestartIsDroppedOnceOld()
    {
        await Take(uploads, Part(0, 6), "abc");
        time.Advance(TimeSpan.FromDays(1.1));
        IPartUploads restarted = new IPartUploads.Factory().Create(time);

        await Take(restarted, Part(0, 6) with { Id = new('b', 32) }, "abc");

        Assert.Single(Directory.GetFiles(folder));
    }

    [Theory]
    [InlineData("../../evil", 0, 6, 3)]
    [InlineData(null, -1, 6, 3)]
    [InlineData(null, 4, 6, 3)]
    [InlineData(null, 0, 0, 0)]
    public async Task APartThatMakesNoSenseIsRefused(string? given, long offset, long size, long length)
    {
        using MemoryStream content = new(new byte[length]);

        PartException refused = await Assert.ThrowsAsync<PartException>(() => uploads.Take(Part(offset, size) with { Id = given ?? id }, content, length, Whole));

        Assert.Equal(400, refused.Status);
    }

    [Fact]
    public async Task APartNeedsItsSizeAndIsNoLargerThanAPartMayBe()
    {
        using MemoryStream content = new();

        Assert.Equal(411, (await Assert.ThrowsAsync<PartException>(() => uploads.Take(Part(0, 3), content, null, Whole))).Status);
        Assert.Equal(400, (await Assert.ThrowsAsync<PartException>(() => uploads.Take(Part(0, long.MaxValue), content, PartUpload.LargestPart + 1L, Whole))).Status);
    }

    private PartUpload Part(long offset, long size)
        => new() { Folder = folder, Owner = "sender", Id = id, Offset = offset, Size = size };

    private static async Task<PartTaken<string>> Take(IPartUploads into, PartUpload part, string text)
    {
        using MemoryStream content = new(Encoding.UTF8.GetBytes(text));
        return await into.Take(part, content, content.Length, Whole);
    }

    private static Task<string> Whole(string path, CancellationToken cancellation)
        => File.ReadAllTextAsync(path, cancellation);
}
