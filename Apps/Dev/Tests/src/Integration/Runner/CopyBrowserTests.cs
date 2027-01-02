namespace Markwardt.Portal.Dev.Tests;

/// <summary>What a run of a change left in its folder that Dev does not have, as its computer shows it.</summary>
public sealed class CopyBrowserTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("browsed-").FullName;
    private readonly DevStand dev;
    private readonly RunnerPaths paths;
    private readonly CopyStore store;
    private readonly CopyBrowser browser;
    private readonly HttpClient http = new();
    private readonly DateTimeOffset checkpoint = new(2027, 1, 2, 3, 4, 5, TimeSpan.Zero);

    public CopyBrowserTests()
    {
        dev = new(Path.Combine(folder, "dev.git"));
        paths = new(Path.Combine(folder, "home")) { Downloads = Path.Combine(folder, "downloads") };
        Repositories repositories = new(paths, new GitTool(paths, new Commands(), http));
        store = new(paths, repositories, new StateFetcher(new PackProtocol()));
        browser = new(paths, store, repositories);
    }

    public void Dispose()
    {
        http.Dispose();
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Lists_only_what_the_change_does_not_hold_a_folder_at_a_time()
    {
        SourceState state = await dev.Commit(("a.txt", "one"), ("src/code.cs", "code"), ("assets/big.bin", "large:content"));
        string app = await Run(state, "change");
        Write(app, "made.txt", "made");
        Write(app, ".hidden", "hidden");
        Write(app, "src/code.out", "made beside");
        Write(app, "assets/small.bin", "made beside a large one");
        Write(app, "bin/deep/x.dll", "built");
        Directory.CreateDirectory(Path.Combine(app, "empty"));

        LocalListing root = await browser.List(new() { ChangeId = "change" });

        Assert.Equal(checkpoint, root.CheckpointTime);
        Assert.Equal(["bin", ".hidden", "made.txt"], root.Files.Select(file => file.Path));
        Assert.All(root.Files, file => Assert.True(file.IsLocal));
        Assert.Equal((true, 0L), (root.Files[0].IsFolder, root.Files[0].Size));
        Assert.Equal(4, root.Files[2].Size);
        Assert.Equal(["src/code.out"], await Listed("change", "src"));
        Assert.Equal(["assets/small.bin"], await Listed("change", "assets"));
        Assert.Equal(["bin/deep"], await Listed("change", "bin"));
        Assert.Equal(["bin/deep/x.dll"], await Listed("change", "bin/deep"));
        Assert.Empty(await Listed("change", "gone"));
    }

    [Fact]
    public async Task Shows_a_change_nothing_once_its_folder_ran_something_else()
    {
        SourceState state = await dev.Commit(("a.txt", "one"));
        string app = await Run(state, "change");
        Write(app, "made.txt", "made");
        Assert.Empty(await Listed("other", ""));

        await Run(state, null);

        Assert.True(File.Exists(Path.Combine(app, "made.txt")));
        Assert.Empty(await Listed("change", ""));
        await Assert.ThrowsAsync<InvalidDataException>(() => browser.Read(new() { ChangeId = "change", Path = "made.txt" }));
    }

    [Fact]
    public async Task Reads_a_file_and_copies_it_into_the_downloads_without_replacing_any()
    {
        SourceState state = await dev.Commit(("a.txt", "one"));
        string app = await Run(state, "change");
        Write(app, "out/log.txt", "built");
        Write(app, "out/none.txt", "");
        Write(paths.Downloads, "log.txt", "had");

        FileContent content = await browser.Read(new() { ChangeId = "change", Path = "out/log.txt" });
        LocalSaved saved = await browser.Save(new() { ChangeId = "change", Path = "out/log.txt" });

        Assert.Equal(("out/log.txt", "built", 5L, false), (content.Path, content.Text, content.Size, content.IsTruncated));
        Assert.Equal("", (await browser.Read(new() { ChangeId = "change", Path = "out/none.txt" })).Text);
        Assert.Equal("log (2).txt", saved.Name);
        Assert.Equal("built", await File.ReadAllTextAsync(Path.Combine(paths.Downloads, "log (2).txt")));
        Assert.Equal("had", await File.ReadAllTextAsync(Path.Combine(paths.Downloads, "log.txt")));
    }

    [Fact]
    public async Task Follows_no_link_and_leaves_no_folder()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        SourceState state = await dev.Commit(("a.txt", "one"));
        string app = await Run(state, "change");
        Write(folder, "secret/key.txt", "secret");
        File.CreateSymbolicLink(Path.Combine(app, "key"), Path.Combine(folder, "secret", "key.txt"));
        Directory.CreateSymbolicLink(Path.Combine(app, "door"), Path.Combine(folder, "secret"));

        Assert.Empty(await Listed("change", ""));
        Assert.Empty(await Listed("change", "door"));
        foreach (string path in (string[])["key", "door/key.txt", "../../state.json", "/etc/hostname"])
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => browser.Read(new() { ChangeId = "change", Path = path }));
            await Assert.ThrowsAsync<InvalidDataException>(() => browser.Save(new() { ChangeId = "change", Path = path }));
        }
    }

    private async Task<string> Run(SourceState state, string? change)
    {
        using ICopy copy = await store.Prepare(dev.Client, new() { Id = "job", Kind = RunnerJobKind.Action, SuiteId = "suite", ProductId = "product", ProductFolder = "App", CopyKey = "line-1", Folders = ["App"], ChangeId = change, CheckpointTime = change is null ? null : checkpoint }, new() { Sources = [state] });
        return Path.Combine(copy.Folder, "App");
    }

    private void Write(string root, string path, string content)
    {
        string file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private async Task<string[]> Listed(string change, string path)
        => [.. (await browser.List(new() { ChangeId = change, Path = path })).Files.Select(file => file.Path)];
}
