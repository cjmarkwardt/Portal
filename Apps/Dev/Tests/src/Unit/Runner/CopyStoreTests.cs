namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// The runner's local copies: only what is missing is fetched, and only what it put there is removed.
/// </summary>
public sealed class CopyStoreTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("copies-").FullName;

    private readonly Mock<IDevClient> client = new();

    private readonly Dictionary<string, string> contents = [];

    private readonly List<string> downloaded = [];

    private readonly ConcurrentDictionary<string, bool> dropped = new();

    public CopyStoreTests()
        => client.Setup(item => item.Download(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Action<int>?>(), It.IsAny<CancellationToken>()))
            .Returns((string _, string sha, string file, Action<int>? received, CancellationToken _) =>
            {
                lock (downloaded)
                {
                    downloaded.Add(sha);
                }

                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                received?.Invoke(contents[sha].Length);
                if (dropped.TryRemove(sha, out _))
                {
                    throw new IOException("The connection dropped.");
                }

                return File.WriteAllTextAsync(file, contents[sha]);
            });

    public void Dispose()
        => Directory.Delete(folder, true);

    [Fact]
    public async Task Fetches_only_what_the_copy_lacks_and_keeps_what_runs_made()
    {
        CopyStore store = new(new RunnerPaths(folder));
        RunnerJob job = Job("line-1");
        using (ICopy first = await store.Prepare(client.Object, job, Manifest(("a.txt", "one"), ("b.txt", "two"))))
        {
            await File.WriteAllTextAsync(Path.Combine(first.Folder, "App", "built.bin"), "made by a run");
        }

        downloaded.Clear();
        using ICopy second = await store.Prepare(client.Object, job, Manifest(("a.txt", "one"), ("c.txt", "three")));

        Assert.Equal([Sha("three")], downloaded);
        Assert.False(File.Exists(Path.Combine(second.Folder, "App", "b.txt")));
        Assert.Equal("three", await File.ReadAllTextAsync(Path.Combine(second.Folder, "App", "c.txt")));
        Assert.True(File.Exists(Path.Combine(second.Folder, "App", "built.bin")));
    }

    [Fact]
    public async Task Refuses_a_path_that_leads_out_of_the_copy()
    {
        CopyStore store = new(new RunnerPaths(folder));

        await Assert.ThrowsAsync<InvalidDataException>(() => store.Prepare(client.Object, Job("line-2"), Manifest(("../../outside.txt", "bad"))));
    }

    [Fact]
    public async Task Gives_a_folder_of_its_own_cloned_from_the_one_something_runs_from()
    {
        CopyStore store = new(new RunnerPaths(folder));
        using ICopy running = await store.Prepare(client.Object, Job("line-3"), Manifest(("a.txt", "one")));
        await File.WriteAllTextAsync(Path.Combine(running.Folder, "App", "built.bin"), "made by a run");
        downloaded.Clear();

        using ICopy next = await store.Prepare(client.Object, Job("line-3"), Manifest(("a.txt", "one")));

        Assert.NotEqual(running.Folder, next.Folder);
        Assert.True(File.Exists(Path.Combine(next.Folder, "App", "built.bin")));
        Assert.Empty(downloaded);
    }

    [Fact]
    public async Task Keeps_two_idle_folders_of_a_key()
    {
        CopyStore store = new(new RunnerPaths(folder));
        List<ICopy> held = [];
        for (int index = 0; index < 4; index++)
        {
            held.Add(await store.Prepare(client.Object, Job("line-5"), Manifest(("a.txt", "one"))));
        }

        foreach (ICopy copy in held)
        {
            copy.Dispose();
        }

        Assert.Equal(2, Directory.GetDirectories(Path.Combine(folder, "copies")).Length);
    }

    [Fact]
    public async Task Gives_replaced_files_the_current_time_and_starts_clean_when_asked()
    {
        CopyStore store = new(new RunnerPaths(folder));
        DateTime started = DateTime.UtcNow.AddSeconds(-1);
        string built;
        using (ICopy first = await store.Prepare(client.Object, Job("line-6"), Manifest(("a.txt", "one"))))
        {
            built = Path.Combine(first.Folder, "App", "built.bin");
            await File.WriteAllTextAsync(built, "made by a run");
        }

        using (ICopy second = await store.Prepare(client.Object, Job("line-6"), Manifest(("a.txt", "two"))))
        {
            Assert.True(File.GetLastWriteTimeUtc(Path.Combine(second.Folder, "App", "a.txt")) >= started);
            Assert.True(File.Exists(built));
        }

        downloaded.Clear();
        using ICopy clean = await store.Prepare(client.Object, Job("line-6") with { IsClean = true }, Manifest(("a.txt", "two")));

        Assert.False(File.Exists(built));
        Assert.Equal("two", await File.ReadAllTextAsync(Path.Combine(clean.Folder, "App", "a.txt")));
        Assert.Empty(downloaded);
    }

    [Fact]
    public async Task Prepares_a_folder_that_was_never_used_when_asked_to_start_clean()
    {
        CopyStore store = new(new RunnerPaths(folder));

        using ICopy clean = await store.Prepare(client.Object, Job("release-1") with { IsClean = true }, Manifest(("a.txt", "one")));

        Assert.Equal("one", await File.ReadAllTextAsync(Path.Combine(clean.Folder, "App", "a.txt")));
    }

    [Fact]
    public async Task Keeps_a_content_in_the_store_only_while_no_folder_holds_it()
    {
        CopyStore store = new(new RunnerPaths(folder));
        string blobs = Path.Combine(folder, "blobs");
        using (await store.Prepare(client.Object, Job("line-7"), Manifest(("a.txt", "one"), ("b.txt", "two"))))
        {
            Assert.Empty(Directory.GetFiles(blobs));
        }

        downloaded.Clear();
        using (ICopy other = await store.Prepare(client.Object, Job("line-8"), Manifest(("c.txt", "one"))))
        {
            Assert.Equal("one", await File.ReadAllTextAsync(Path.Combine(other.Folder, "App", "c.txt")));
        }

        store.Discard("line-7");
        store.Discard("line-8");

        Assert.Empty(downloaded);
        Assert.Empty(Directory.GetDirectories(Path.Combine(folder, "copies")));
        Assert.Equal([Sha("one"), Sha("two")], Directory.GetFiles(blobs).Select(file => Path.GetFileName(file)).Order(StringComparer.Ordinal).OrderBy(name => name == Sha("one") ? 0 : 1));
    }

    [Fact]
    public async Task Removes_a_folder_that_is_given_up_and_keeps_its_contents()
    {
        CopyStore store = new(new RunnerPaths(folder));
        using (ICopy copy = await store.Prepare(client.Object, Job("change-1"), Manifest(("a.txt", "one"))))
        {
            copy.Discard();
            Assert.False(Directory.Exists(copy.Folder));
        }

        downloaded.Clear();
        using ICopy again = await store.Prepare(client.Object, Job("change-1"), Manifest(("a.txt", "one")));

        Assert.Empty(downloaded);
    }

    [Fact]
    public async Task Says_how_far_the_download_is_and_tries_a_dropped_file_again()
    {
        CopyStore store = new(new RunnerPaths(folder));
        List<(string Activity, int? Percent)> shown = [];
        Mock<IJobReporter> reporter = new();
        reporter.Setup(item => item.Show(It.IsAny<string>(), It.IsAny<int?>())).Callback((string activity, int? percent) => shown.Add((activity, percent)));
        dropped[Sha("two")] = true;

        using ICopy copy = await store.Prepare(client.Object, Job("line-4"), Manifest(("a.txt", "one"), ("b.txt", "two"), ("c.txt", "one")), reporter.Object);

        Assert.Equal("Checking files", shown[0].Activity);
        Assert.Equal(("Downloading files: 2 of 2, 0 KB of 0 KB", 100), shown[^1]);
        Assert.Equal(2, downloaded.Count(sha => sha == Sha("two")));
        Assert.Equal("one", await File.ReadAllTextAsync(Path.Combine(copy.Folder, "App", "c.txt")));
        Assert.Empty(Directory.GetFiles(Path.Combine(folder, "blobs"), "*.part"));
    }

    private RunnerJob Job(string key)
        => new() { Id = "job", Kind = RunnerJobKind.Action, SuiteId = "suite", ProductId = "product", ProductFolder = "App", CopyKey = key, Folders = ["App"] };

    private SourceManifest Manifest(params (string Path, string Content)[] files)
        => new()
        {
            Files = [.. files.Select(file =>
            {
                contents[Sha(file.Content)] = file.Content;
                return new SourceFile { Product = "App", Path = file.Path, Sha256 = Sha(file.Content), Size = file.Content.Length };
            })],
        };

    private string Sha(string content)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
}
