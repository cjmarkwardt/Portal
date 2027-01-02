namespace Markwardt.Portal.Dev.Tests;

/// <summary>The folders actions run in, filled from a repository that git serves: only what differs is fetched and written.</summary>
public sealed class CopyStoreTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("copies-").FullName;
    private readonly DevStand dev;
    private readonly CopyStore store;
    private readonly Repositories repositories;
    private readonly HttpClient http = new();

    public CopyStoreTests()
    {
        dev = new(Path.Combine(folder, "dev.git"));
        RunnerPaths paths = new(Path.Combine(folder, "home"));
        repositories = new(paths, new GitTool(paths, new Commands(), http));
        store = new(paths, repositories, new StateFetcher(new PackProtocol()));
    }

    public void Dispose()
    {
        http.Dispose();
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Fetches_and_writes_only_what_differs_and_keeps_what_runs_made()
    {
        string noise = Noise(300000);
        SourceState one = await dev.Commit(("a.txt", "one"), ("same.txt", noise), ("gone.txt", "gone"), ("run.sh", "true"));
        SourceState two = await dev.Commit(("a.txt", "two"), ("same.txt", noise), ("new/b.txt", "b"), ("run.sh", "true"));
        string app;
        using (ICopy first = await Prepare("line-1", one))
        {
            app = Path.Combine(first.Folder, "App");
            Assert.Equal("one", await File.ReadAllTextAsync(Path.Combine(app, "a.txt")));
            Assert.Equal(noise, await File.ReadAllTextAsync(Path.Combine(app, "same.txt")));
            Assert.True(OperatingSystem.IsWindows() || File.GetUnixFileMode(Path.Combine(app, "run.sh")).HasFlag(UnixFileMode.UserExecute));
            await File.WriteAllTextAsync(Path.Combine(app, "built.bin"), "made by a run");
            await File.WriteAllTextAsync(Path.Combine(app, "run.sh"), "altered by a run");
        }

        DateTime written = File.GetLastWriteTimeUtc(Path.Combine(app, "same.txt"));
        long all = dev.Sent.Single().Sent;
        dev.Sent.Clear();
        using ICopy second = await Prepare("line-1", two);

        Assert.True(all > 100000);
        Assert.True(dev.Sent.Single().Sent < 2000, $"{dev.Sent.Single().Sent} bytes");
        Assert.Equal(app, Path.Combine(second.Folder, "App"));
        Assert.Equal(["a.txt", "b.txt", "built.bin", "run.sh", "same.txt"], Names(app));
        Assert.Equal(("two", "true"), (await File.ReadAllTextAsync(Path.Combine(app, "a.txt")), await File.ReadAllTextAsync(Path.Combine(app, "run.sh"))));
        Assert.Equal(written, File.GetLastWriteTimeUtc(Path.Combine(app, "same.txt")));
    }

    [Fact]
    public async Task Fetches_nothing_for_a_state_that_is_there_or_was()
    {
        SourceState one = await dev.Commit(("a.txt", "one"));
        SourceState two = await dev.Commit(("a.txt", "two"), ("big.bin", "large:content"));
        (await Prepare("line-1", one)).Dispose();
        (await Prepare("line-1", two)).Dispose();
        dev.Sent.Clear();

        using ICopy back = await Prepare("line-1", one);

        Assert.Equal("one", await File.ReadAllTextAsync(Path.Combine(back.Folder, "App", "a.txt")));
        Assert.Equal(["a.txt"], Names(back.Folder));
        Assert.Empty(dev.Sent);
    }

    [Fact]
    public async Task Writes_files_as_they_are_stored_and_leaves_links_out()
    {
        SourceState state = await dev.Commit((".gitattributes", "*.txt text eol=crlf ident\n*.bin filter=lfs\n"), ("a.txt", "$Id$\nline\n"), ("big.bin", "large:content"), ("link", "link:/etc"));

        using ICopy copy = await Prepare("line-1", state);

        Assert.Equal([".gitattributes", "a.txt", "big.bin"], Names(copy.Folder));
        Assert.Equal("$Id$\nline\n", await File.ReadAllTextAsync(Path.Combine(copy.Folder, "App", "a.txt")));
        Assert.Equal("content", await File.ReadAllTextAsync(Path.Combine(copy.Folder, "App", "big.bin")));
    }

    [Fact]
    public async Task A_clean_start_removes_what_runs_left_and_restores_what_they_altered()
    {
        SourceState state = await dev.Commit(("a.txt", "one"), ("sub/big.bin", "large:content"), (".gitignore", "out/\n"));
        string app;
        using (ICopy first = await Prepare("line-1", state))
        {
            app = Path.Combine(first.Folder, "App");
            Directory.CreateDirectory(Path.Combine(app, "out", "deep"));
            await File.WriteAllTextAsync(Path.Combine(app, "out", "deep", "made.txt"), "made");
            await File.WriteAllTextAsync(Path.Combine(app, "sub", "big.bin"), "altered");
            await File.WriteAllTextAsync(Path.Combine(first.Folder, "beside.txt"), "made");
            File.Delete(Path.Combine(app, "a.txt"));
        }

        using ICopy clean = await Prepare("line-1", state, true);

        Assert.Equal([".gitignore", "a.txt", "big.bin"], Names(clean.Folder));
        Assert.Equal(["sub"], Directory.GetDirectories(app).Select(path => Path.GetFileName(path)));
        Assert.Equal("content", await File.ReadAllTextAsync(Path.Combine(app, "sub", "big.bin")));
    }

    [Fact]
    public async Task Gives_a_folder_of_its_own_made_from_the_one_something_runs_from_and_keeps_two()
    {
        SourceState state = await dev.Commit(("a.txt", "one"), ("big.bin", "large:content"));
        List<ICopy> held = [await Prepare("line-1", state)];
        await File.WriteAllTextAsync(Path.Combine(held[0].Folder, "App", "built.bin"), "made by a run");
        dev.Sent.Clear();
        for (int index = 0; index < 3; index++)
        {
            held.Add(await Prepare("line-1", state));
        }

        Assert.Equal(4, held.Select(copy => copy.Folder).Distinct().Count());
        Assert.True(File.Exists(Path.Combine(held[3].Folder, "App", "built.bin")));
        Assert.Empty(dev.Sent);
        held.ForEach(copy => copy.Dispose());
        Assert.Equal(2, Directory.GetDirectories(Path.Combine(folder, "home", "copies")).Length);
    }

    [Fact]
    public async Task Takes_a_large_file_from_another_folder_and_goes_on_with_one_cut_off()
    {
        SourceState state = await dev.Commit(("big.bin", $"large:{Noise(200000)}"), ("same.bin", "large:small"));
        SourceState other = await dev.Commit(("moved.bin", "large:small"));
        List<(string Activity, int? Percent)> shown = [];
        Mock<IJobReporter> reporter = new();
        reporter.Setup(item => item.Show(It.IsAny<string>(), It.IsAny<int?>())).Callback((string activity, int? percent) =>
        {
            lock (shown)
            {
                shown.Add((activity, percent));
            }
        });
        IStatePlace place = repositories.Place("suite");
        await new StateFetcher(new PackProtocol()).Bring(dev.Client, "job", state, place);
        dev.Sent.Clear();
        dev.CutsAfter = 3;

        using ICopy copy = await Prepare("line-1", state, reporter: reporter.Object);
        Assert.Equal(200005, dev.Sent.Sum(item => item.Sent));
        Assert.Contains(dev.Sent, item => item.Offset == 3);
        Assert.Equal(100, shown[^1].Percent);
        dev.Sent.Clear();
        using ICopy second = await Prepare("line-2", other);

        Assert.Equal("small", await File.ReadAllTextAsync(Path.Combine(second.Folder, "App", "moved.bin")));
        Assert.DoesNotContain(dev.Sent, item => item.Path.StartsWith(DevRoutes.RunnerLfs, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_fetch_cut_off_is_made_again_and_what_goes_unused_is_removed()
    {
        SourceState one = await dev.Commit(("a.txt", Noise(50000)));
        SourceState two = await dev.Commit(("a.txt", "two"));
        dev.CutsAfter = 2000;
        (await Prepare("line-1", one)).Dispose();
        (await Prepare("line-1", two)).Dispose();
        string plain = Path.Combine(folder, "home", "repositories", "suite-product.git", "plain");
        File.SetLastWriteTimeUtc(Path.Combine(plain, $"{one.Commit}.json"), DateTime.UtcNow.AddDays(-40));

        await repositories.Tidy();
        dev.Sent.Clear();
        (await Prepare("line-1", two)).Dispose();
        Assert.Empty(dev.Sent);
        Assert.Equal([$"{two.Commit}.json"], Directory.GetFiles(plain).Select(file => Path.GetFileName(file)));

        File.SetLastWriteTimeUtc(Path.Combine(plain, $"{two.Commit}.json"), DateTime.UtcNow.AddDays(-40));
        await repositories.Tidy();
        Assert.Empty(Directory.GetDirectories(Path.Combine(folder, "home", "repositories")));
    }

    private async Task<ICopy> Prepare(string key, SourceState state, bool isClean = false, IJobReporter? reporter = null)
        => await store.Prepare(dev.Client, new() { Id = "job", Kind = RunnerJobKind.Action, SuiteId = "suite", ProductId = "product", ProductFolder = "App", CopyKey = key, Folders = ["App"], IsClean = isClean }, new() { Sources = [state] }, reporter);

    private string[] Names(string path)
        => [.. Directory.GetFiles(path, "*", SearchOption.AllDirectories).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal)];

    private string Noise(int length)
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(length))[..length];
}
