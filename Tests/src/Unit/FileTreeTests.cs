namespace Markwardt.Portal.Tests;

public sealed class FileTreeTests : IDisposable
{
    private readonly TempFolder source = new();
    private readonly FileTree tree = new(new CommandRunner());

    // In memory, so that it is another device than the source wherever the temporary folder is not in memory too.
    private readonly string copy = Directory.CreateDirectory($"/dev/shm/pt-{Guid.NewGuid():N}").FullName;

    public void Dispose()
    {
        source.Dispose();
        Directory.Delete(copy, true);
    }

    [Fact]
    public async Task ACopyToAnotherDriveKeepsTimesPermissionsLinksAndHoles()
    {
        string item = Directory.CreateDirectory(source.File("item/inside")).Parent!.FullName;
        byte[] content = RandomNumberGenerator.GetBytes((3 * 1024 * 1024) + 7);
        await File.WriteAllBytesAsync(Path.Combine(item, "inside", "data"), content);
        await File.WriteAllTextAsync(Path.Combine(item, "empty"), string.Empty);
        await using (FileStream holes = File.Create(Path.Combine(item, "holes")))
        {
            holes.Position = 64 * 1024 * 1024;
            await holes.WriteAsync("end"u8.ToArray());
        }

        File.CreateSymbolicLink(Path.Combine(item, "link"), "inside/nowhere");
        File.SetLastWriteTimeUtc(Path.Combine(item, "inside", "data"), new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc));
        File.SetUnixFileMode(Path.Combine(item, "inside", "data"), UnixFileMode.UserRead);
        Directory.SetLastWriteTimeUtc(Path.Combine(item, "inside"), new DateTime(2021, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        List<FileRecord> records = await tree.CopyRecorded(source.Path, copy, ["item"]).ToListAsync();
        await tree.Verify(copy, records.ToAsyncEnumerable());

        Assert.Equal(content, await File.ReadAllBytesAsync(Path.Combine(copy, "item/inside/data")));
        foreach (string path in (string[])["item/inside/data", "item/inside", "item/empty", "item/holes", "item/link", "item"])
        {
            FileFacts before = UnixFiles.Look(source.File(path))!;
            FileFacts after = UnixFiles.Look(Path.Combine(copy, path))!;
            Assert.Equal((path, before.Kind, before.Mode, before.Written), (path, after.Kind, after.Mode, after.Written));
        }

        FileFacts sparse = UnixFiles.Look(Path.Combine(copy, "item/holes"))!;
        Assert.Equal((64 * 1024 * 1024) + 3, sparse.Size);
        Assert.True(sparse.Room < 2 * 1024 * 1024, $"{sparse.Room}");
        Assert.Equal("inside/nowhere", new FileInfo(Path.Combine(copy, "item/link")).LinkTarget);

        // A folder comes after all that is in it.
        Assert.Equal("item", records[^1].Path);
        Assert.True(records.FindIndex(record => record.Path == "item/inside") > records.FindIndex(record => record.Path == "item/inside/data"));
    }

    [Fact]
    public async Task OneFileUnderSeveralNamesIsCopiedOnceEvenWhereCpIsRunMoreThanOnce()
    {
        string[] names = [.. Enumerable.Range(0, 1001).Select(number => $"{number:0000}")];
        await File.WriteAllTextAsync(source.File(names[0]), "shared");
        foreach (string name in names[1..^1])
        {
            await File.WriteAllTextAsync(source.File(name), name);
        }

        UnixFiles.Link(source.File(names[0]), source.File(names[^1]));
        string inside = Directory.CreateDirectory(source.File("folder")).FullName;
        UnixFiles.Link(source.File(names[0]), Path.Combine(inside, "third"));
        File.SetUnixFileMode(inside, UnixFileMode.UserRead | UnixFileMode.UserExecute);

        List<FileRecord> records = await tree.CopyRecorded(source.Path, copy, [.. names, "folder"]).ToListAsync();
        await tree.Verify(copy, records.ToAsyncEnumerable());

        FileFacts first = UnixFiles.Look(Path.Combine(copy, names[0]))!;
        Assert.Equal(3u, first.Names);
        Assert.Equal(first.Number, UnixFiles.Look(Path.Combine(copy, names[^1]))!.Number);
        Assert.Equal(first.Number, UnixFiles.Look(Path.Combine(copy, "folder/third"))!.Number);
        Assert.Single(records, record => record.Path is "0000" or "1000" or "folder/third" && record.Hash is not null);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.Combine(copy, "folder")));
        File.SetUnixFileMode(Path.Combine(copy, "folder"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Fact]
    public async Task ACopyThatIsNotWhatWasReadIsNotTaken()
    {
        await File.WriteAllTextAsync(source.File("data"), "kept");
        List<FileRecord> records = await tree.CopyRecorded(source.Path, copy, ["data"]).ToListAsync();
        string path = Path.Combine(copy, "data");
        DateTime written = File.GetLastWriteTimeUtc(path);
        await File.WriteAllTextAsync(path, "lost");
        File.SetLastWriteTimeUtc(path, written);

        IOException refused = await Assert.ThrowsAsync<IOException>(() => tree.Verify(copy, records.ToAsyncEnumerable()));

        Assert.Contains("differs", refused.Message);
    }

    [Fact]
    public async Task OnlyWhatIsStillAsItWasRecordedIsDeleted()
    {
        Directory.CreateDirectory(source.File("item/emptied"));
        await File.WriteAllTextAsync(source.File("item/same"), "same");
        await File.WriteAllTextAsync(source.File("item/changed"), "before");
        List<FileRecord> records = await tree.CopyRecorded(source.Path, copy, ["item"]).ToListAsync();
        await File.WriteAllTextAsync(source.File("item/changed"), "changed since");

        await tree.DeleteRecorded(source.Path, records.ToAsyncEnumerable());

        Assert.Equal(["changed"], Directory.EnumerateFileSystemEntries(source.File("item")).Select(path => Path.GetFileName(path)));
    }

    [Fact]
    public async Task ARenameToAnotherDriveDoesNothingAndSaysSo()
    {
        await File.WriteAllTextAsync(source.File("data"), "kept");
        Drives drives = new();
        bool isOne = UnixFiles.Look(source.Path)!.Device == UnixFiles.Look(copy)!.Device;

        Assert.Equal(isOne, drives.CanRename(source.File("data"), copy));
        Assert.Equal(isOne, tree.Rename(source.File("data"), Path.Combine(copy, "data")));
        Assert.Equal(!isOne, File.Exists(source.File("data")));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("/item", false)]
    [InlineData("/item/deep/mount\\040point", false)]
    [InlineData("/item2", true)]
    public void NothingIsRenamedThatADriveIsMountedIn(string mount, bool expected)
    {
        Directory.CreateDirectory(source.File("item"));
        string target = Directory.CreateDirectory(source.File("target")).FullName;
        string mounts = source.File("mountinfo");
        File.WriteAllText(mounts, $"21 1 8:1 / / rw - ext4 /dev/a rw\n22 21 8:2 / {new Drives().Resolve(source.Path)}{mount} rw - ext4 /dev/b rw\n");

        Assert.Equal(expected, new Drives(mounts).CanRename(source.File("item"), target));
    }
}
