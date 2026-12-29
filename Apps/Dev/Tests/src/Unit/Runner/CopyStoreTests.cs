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

    public CopyStoreTests()
        => client.Setup(item => item.Download(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string _, string sha, string file, CancellationToken _) =>
            {
                downloaded.Add(sha);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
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
    public async Task Waits_while_something_runs_from_the_copy()
    {
        CopyStore store = new(new RunnerPaths(folder));
        ICopy held = await store.Prepare(client.Object, Job("line-3"), Manifest(("a.txt", "one")));

        Task<ICopy> next = store.Prepare(client.Object, Job("line-3"), Manifest(("a.txt", "two")));
        await Task.Delay(100);
        Assert.False(next.IsCompleted);
        held.Dispose();

        (await next).Dispose();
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
