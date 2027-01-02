namespace Markwardt.Portal.Dev.Tests;

/// <summary>What of a change's files is only on the computer the page is on.</summary>
public sealed class LocalFilesTests
{
    private readonly Mock<ILocalRunner> runner = new();
    private readonly Mock<IDevScripts> scripts = new();
    private readonly DateTimeOffset checkpoint = new(2027, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private readonly LocalFiles files;

    public LocalFilesTests()
    {
        scripts.Setup(item => item.IsLoopbackAllowed(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        runner.Setup(item => item.Find(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new LocalRunnerState { Platform = "linux", Status = new() { Version = "1", MachineId = "m", Name = "n", Platform = "linux" } });
        Holds("", Folder("bin"), File("made.txt"), File("a.txt"));
        Holds("bin", File("bin/x.dll"));
        files = new(runner.Object, scripts.Object);
    }

    [Fact]
    public async Task AreAddedToWhatTheChangeHoldsFoldersFirst()
    {
        IReadOnlyList<FileEntry> listed = await files.Add("change", "", [new() { Path = "src", Name = "src", IsFolder = true }, new() { Path = "a.txt", Name = "a.txt" }]);
        await files.Add("change", "bin", []);

        Assert.Equal([("bin", true), ("src", false), ("a.txt", false), ("made.txt", true)], listed.Select(entry => (entry.Path, entry.IsLocal)));
        Assert.True(files.IsLocal("change", "bin"));
        Assert.True(files.IsLocal("change", "bin/x.dll"));
        Assert.True(files.IsLocal("change", "made.txt"));
        Assert.False(files.IsLocal("change", "a.txt"));
        Assert.False(files.IsLocal("change", "src/made.txt"));
        Assert.False(files.IsLocal("other", "made.txt"));
    }

    [Fact]
    public async Task AreSaidToBeBehindWhenAnEarlierCheckpointLeftThem()
    {
        Assert.False(files.IsBehind("change", checkpoint));

        await files.Add("change", "", []);

        Assert.False(files.IsBehind("change", checkpoint));
        Assert.True(files.IsBehind("change", checkpoint.AddMinutes(1)));
    }

    [Fact]
    public async Task AreLookedForByPath()
    {
        Assert.True(await files.Has("change", "bin/x.dll"));
        Assert.False(await files.Has("change", "bin/gone.dll"));
    }

    [Fact]
    public async Task AreNotAskedForWhereTheBrowserWouldAskThePersonFirst()
    {
        scripts.Setup(item => item.IsLoopbackAllowed(It.IsAny<CancellationToken>())).ReturnsAsync(false);

        Assert.Empty(await files.Add("change", "", []));

        runner.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AreLookedForOnceWhereNoRunnerIsUntilLookedForAgain()
    {
        runner.Setup(item => item.Find(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new LocalRunnerState { Platform = "linux" });

        await files.Add("change", "", []);
        await files.Add("change", "bin", []);
        runner.Verify(item => item.Find(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

        files.Reset();
        await files.Add("change", "", []);
        runner.Verify(item => item.Find(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task AreForgottenWhereTheRunnerNoLongerAnswers()
    {
        await files.Add("change", "", []);
        runner.Setup(item => item.Send(It.IsAny<IRequest<LocalListing>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new DevError("The runner of this computer does not answer."));

        IReadOnlyList<FileEntry> listed = await files.Add("change", "", []);

        Assert.Empty(listed);
        Assert.False(files.IsLocal("change", "made.txt"));
    }

    private static FileEntry Folder(string path) => new() { Path = path, Name = path[(path.LastIndexOf('/') + 1)..], IsFolder = true, IsLocal = true };

    private static FileEntry File(string path) => new() { Path = path, Name = path[(path.LastIndexOf('/') + 1)..], IsLocal = true };

    private void Holds(string path, params FileEntry[] entries)
        => runner.Setup(item => item.Send(It.Is<IRequest<LocalListing>>(request => ((GetLocalFiles)request).Path == path), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LocalListing { CheckpointTime = checkpoint, Files = entries });
}
