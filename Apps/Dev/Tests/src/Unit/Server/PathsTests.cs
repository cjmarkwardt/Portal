namespace Markwardt.Portal.Dev.Tests;

/// <summary>Copies of folders, as backups and restores make them.</summary>
public sealed class PathsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("devpaths-").FullName;

    [Fact]
    public async Task OnlyWhatDiffersIsWritten()
    {
        string from = await Folder("from", ("same.txt", "same"), ("in/changed.txt", "new"), ("added.txt", "added"));
        string to = await Folder("to", ("same.txt", "same"), ("in/changed.txt", "old"), ("gone/gone.txt", "gone"), ("cut.partial", "ad"));
        File.SetLastWriteTimeUtc(Path.Combine(to, "same.txt"), File.GetLastWriteTimeUtc(Path.Combine(from, "same.txt")));
        string same = await Inode(Path.Combine(to, "same.txt"));
        File.SetLastWriteTimeUtc(Path.Combine(to, "in", "changed.txt"), DateTime.UtcNow.AddDays(-1));

        Paths.Copy(from, to);

        Assert.Equal(["added.txt", "in/changed.txt", "same.txt"], Names(to));
        Assert.Equal("new", await File.ReadAllTextAsync(Path.Combine(to, "in", "changed.txt")));
        Assert.Equal(same, await Inode(Path.Combine(to, "same.txt")));
        Assert.False(Directory.Exists(Path.Combine(to, "gone")));
    }

    [Fact]
    public async Task ASharedFileIsNeverWrittenInto()
    {
        string from = await Folder("from", ("a.txt", "one"), ("a.txt.partial", "two"), ("a.txt.link", "three"));
        string first = Path.Combine(root, "first");
        string second = Path.Combine(root, "second");
        Paths.Copy(from, first);
        Paths.Copy(from, second, first);
        Assert.Equal(await Inode(Path.Combine(first, "a.txt")), await Inode(Path.Combine(second, "a.txt")));

        await File.WriteAllTextAsync(Path.Combine(from, "a.txt"), "other");
        Paths.Copy(from, second, first);

        Assert.Equal("one", await File.ReadAllTextAsync(Path.Combine(first, "a.txt")));
        Assert.Equal("other", await File.ReadAllTextAsync(Path.Combine(second, "a.txt")));
        Assert.Equal(["a.txt", "a.txt.link", "a.txt.partial"], Names(second));
    }

    [Fact]
    public async Task WhatIsNotThereLeavesNothing()
    {
        string to = await Folder("to", ("a.txt", "a"));

        Paths.Copy(Path.Combine(root, "none"), to);

        Assert.False(Directory.Exists(to));
    }

    public void Dispose()
        => Directory.Delete(root, true);

    private async Task<string> Folder(string name, params (string Path, string Text)[] files)
    {
        string folder = Path.Combine(root, name);

        foreach ((string path, string text) in files)
        {
            string file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, text);
        }

        return folder;
    }

    private static string[] Names(string folder)
        => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file)).Order(StringComparer.Ordinal)];

    private static async Task<string> Inode(string file)
    {
        using Process process = Process.Start(new ProcessStartInfo("stat", ["-c", "%i", file]) { RedirectStandardOutput = true })!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output.Trim();
    }
}
