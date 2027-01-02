namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>
/// The server's worker: suites are plain folders, and changes are made in the repositories alone.
/// </summary>
public sealed class ServerTests
{
    [Fact]
    public async Task WhatIsSentBackIsCommittedWithoutAnyCopy()
    {
        await using WorkerFixture worker = await Start();
        byte[] large = RandomNumberGenerator.GetBytes(2000);
        string folder = worker.Folder("sent");
        await File.WriteAllTextAsync(Path.Combine(folder, ".gitattributes"), "*.bin filter=lfs diff=lfs merge=lfs -text\n");
        await File.WriteAllTextAsync(Path.Combine(folder, "run.sh"), "echo\n");
        await File.WriteAllBytesAsync(Path.Combine(folder, "big.bin"), large);

        CheckpointResult made = await Apply(worker, "c1", folder, [".gitattributes", "run.sh", "big.bin"]);

        Assert.True(made.HasChanges);
        Assert.Equal([".gitattributes", "big.bin", "run.sh"], await Names(worker, worker.Change("c1")));
        Assert.StartsWith("version https://git-lfs", await Git(worker, "cat-file", "blob", "changes/c1:big.bin"));
        Assert.StartsWith("100755", await Git(worker, "ls-tree", "changes/c1", "run.sh"));
        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c1") });
        Assert.Equal(large.Length, files.Files.Single(file => file.Name == "big.bin").Size);
        Assert.Contains("Co-authored-by: Ben <ben@example.com>", await Git(worker, "log", "-1", "--format=%B", "changes/c1"));
        CheckpointResult recorded = await worker.Send(new Checkpoint { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeId = "c1", Title = "Change" });
        Assert.Equal((made.Commit, true), (recorded.Commit, recorded.HasChanges));

        CheckpointResult same = await Apply(worker, "c1", folder, ["run.sh"]);
        Assert.Equal(made.Commit, same.Commit);
        CheckpointResult removed = await Apply(worker, "c1", folder, [], ["run.sh", "never-there.txt"]);
        Assert.Equal([".gitattributes", "big.bin"], await Names(worker, worker.Change("c1")));
        Assert.NotEqual(made.Commit, removed.Commit);
        AssertNoCopies(worker);
    }

    [Fact]
    public async Task ALargeFileIsAskedForOnceAndTheWorkTakenInOnlyOnceItArrived()
    {
        await using WorkerFixture worker = await Start();
        byte[] content = RandomNumberGenerator.GetBytes(2000);
        string id = Convert.ToHexStringLower(SHA256.HashData(content));
        Dictionary<string, byte[]?> files = new() { [".gitattributes"] = "*.bin filter=lfs diff=lfs merge=lfs -text\n"u8.ToArray(), ["big.bin"] = Encoding.UTF8.GetBytes($"version https://git-lfs.github.com/spec/v1\noid sha256:{id}\nsize 2000\n") };
        string damaged = Path.Combine(worker.Root, "damaged");
        string whole = Path.Combine(worker.Root, "whole");
        await File.WriteAllBytesAsync(damaged, new byte[2000]);
        await File.WriteAllBytesAsync(whole, content);
        KeepLfs keep = new() { Suite = worker.Suite, ProductId = "p1", Content = new() { Id = id, Size = 2000 }, File = damaged };

        InvalidOperationException early = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Apply("c1", files, wanted: [id]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(keep));
        await worker.Send(keep with { File = whole });
        CheckpointResult applied = await worker.Apply("c1", files);

        Assert.Contains("Not all large files", early.Message);
        Assert.True(applied.HasChanges);
        Assert.Equal(2000, (await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c1") })).Files.Single(file => file.Name == "big.bin").Size);
    }

    [Fact]
    public async Task MovingAPinNeverDropsWorkOfTheChange()
    {
        await using WorkerFixture worker = await Start();
        await Pin(worker, "idle", false);
        await Pin(worker, "worked", false);
        await Apply(worker, "worked", await Sent(worker, "w.txt", "w\n"), ["w.txt"]);
        await Apply(worker, "c1", await Sent(worker, "a.txt", "a\n"), ["a.txt"]);
        Assert.Null((await worker.Merge("c1")).Problem);

        await Pin(worker, "idle", false);
        Assert.Empty(await Names(worker, worker.Change("idle")));
        await Pin(worker, "idle", true);
        await Pin(worker, "worked", true);

        Assert.Equal(["a.txt"], await Names(worker, worker.Change("idle")));
        Assert.Equal(["w.txt"], await Names(worker, worker.Change("worked")));
        AssertNoCopies(worker);
    }

    [Fact]
    public async Task MergesGoByTheAttributesOfTheChange()
    {
        await using WorkerFixture worker = await Start();
        string folder = await Sent(worker, ".gitattributes", "log.txt merge=union\n");
        await File.WriteAllTextAsync(Path.Combine(folder, "log.txt"), "start\n");
        await Apply(worker, "c0", folder, [".gitattributes", "log.txt"]);
        await worker.Merge("c0");
        await Apply(worker, "c1", await Sent(worker, "log.txt", "start\none\n"), ["log.txt"]);
        await Apply(worker, "c2", await Sent(worker, "log.txt", "start\ntwo\n"), ["log.txt"]);
        await worker.Merge("c1");

        MergeOutcome outcome = await worker.Merge("c2", false);

        Assert.Null(outcome.Problem);
        Assert.Equal("start\ntwo\none\n", await worker.Text(worker.Line(), "log.txt"));
        AssertNoCopies(worker);
    }

    [Fact]
    public async Task APushIsTakenOnlyWhenItIsBuiltOnWhatItsJobWasGivenAndHoldsNothingGitWouldTakeForItsOwn()
    {
        await using WorkerFixture worker = await Start();
        await worker.Apply("c1", ("a.txt", "a\n"));
        string start = (await Git(worker, "rev-parse", "changes/c1")).Trim();
        string line = (await Git(worker, "rev-parse", "lines/l1")).Trim();
        string pushed = await worker.Push("c1", new Dictionary<string, byte[]?> { ["b.txt"] = "b"u8.ToArray() });
        string own = Path.Combine(worker.Suite.Location, "data", "repos", "p1.git");

        async Task<string> Refused(string entry, string? parent = null)
        {
            string tree = (await worker.Git(["--git-dir", own, "mktree", "--missing"], entry)).Trim();
            string commit = (await worker.Git(["--git-dir", own, "-c", "user.name=r", "-c", "user.email=r@example.com", "commit-tree", tree, "-p", parent ?? start, "-m", "Work"])).Trim();
            return (await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Push("c1", own, commit, start))).Message;
        }

        string blob = (await Git(worker, "rev-parse", "changes/c1:a.txt")).Trim();
        Assert.Contains("not built on", await Refused($"100644 blob {blob}\ta.txt\n", line));
        Assert.Contains("repository of its own", await Refused($"160000 commit {start}\tinner\n"));
        Assert.Contains("cannot be read", await Refused($"100644 blob {blob}\t.GIT\n"));
        Assert.Contains("name of a file", await Refused($"100644 blob {blob}\ta\\b\n"));
        Assert.Equal(pushed, (await Git(worker, "rev-parse", "refs/pushed/c1")).Trim());
        Assert.Equal(["a.txt"], await Names(worker, worker.Change("c1")));
        AssertNoCopies(worker);
    }

    [Fact]
    public async Task AZipLeavesNothingWrittenOut()
    {
        await using WorkerFixture worker = await Start();
        await worker.Apply("c1", ("a.txt", "a\n"));

        await using ZipArchive zip = await worker.Zip(worker.Change("c1"));


        Assert.Equal(["a.txt"], zip.Entries.Select(entry => entry.FullName));
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data", "shared")));
        AssertNoCopies(worker);
    }

    [Fact]
    public async Task ASuiteIsPlainFoldersAndItsDiskUseIsShownByKind()
    {
        await using WorkerFixture worker = await Start();

        ResourceUse use = await worker.Send(new GetSuiteResources { Suite = worker.Suite });
        TextResult problem = await worker.Send(new CheckHost());

        Assert.Equal(["Repositories And Large Files", "Caches"], use.DiskParts.Select(part => part.Name));
        Assert.True(use is { DiskBytes: > 0, DiskCapacity: > 0 });
        Assert.Empty(problem.Text);
        Assert.False(File.Exists(Path.Combine(worker.Suite.Location, "disk.img")));

        await worker.Send(new DeleteSuiteData { Suite = worker.Suite });
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data")));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    [InlineData("[::1]")]
    public async Task AnImportReachesNothingOfTheServerItself(string host)
    {
        await using WorkerFixture worker = await Start();
        using System.Net.Sockets.TcpListener local = new(System.Net.IPAddress.Loopback, 0);
        local.Start();
        string url = $"https://{host}:{((System.Net.IPEndPoint)local.LocalEndpoint).Port}/a.git";

        InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(new ImportRepository { Suite = worker.Suite, ProductId = "p2", LineId = "l1", Url = url }));

        Assert.Contains("local network", refused.Message);
        Assert.False(local.Pending());
    }

    private static Task<WorkerFixture> Start()
        => WorkerFixture.Start(isDirect: false, isRunner: false);

    private static async Task<string> Sent(WorkerFixture worker, string name, string content)
    {
        string folder = worker.Folder($"sent-{Guid.NewGuid():N}");
        await File.WriteAllTextAsync(Path.Combine(folder, name), content);
        return folder;
    }

    private static async Task<CheckpointResult> Apply(WorkerFixture worker, string changeId, string folder, IReadOnlyList<string> changed, IReadOnlyList<string>? deleted = null)
    {
        Dictionary<string, byte[]?> files = (deleted ?? []).ToDictionary(path => path, _ => (byte[]?)null);

        foreach (string path in changed)
        {
            files[path] = await File.ReadAllBytesAsync(Path.Combine(folder, path));
        }

        return await worker.Apply(changeId, files);
    }

    private static Task Pin(WorkerFixture worker, string changeId, bool moves)
        => worker.Send(new PinChange { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeId = changeId, Moves = moves });

    private static async Task<string[]> Names(WorkerFixture worker, TreeRef tree)
        => [.. (await worker.Send(new ListTree { Suite = worker.Suite, Tree = tree })).Files.Select(file => file.Name).Order(StringComparer.Ordinal)];

    private static async Task<string> Git(WorkerFixture worker, params string[] arguments)
    {
        ProcessStartInfo start = new("git", ["--git-dir", Path.Combine(worker.Suite.Location, "data", "repos", "p1.git"), .. arguments]) { RedirectStandardOutput = true };
        using Process process = Process.Start(start)!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        return output;
    }

    private static void AssertNoCopies(WorkerFixture worker)
    {
        string data = Path.Combine(worker.Suite.Location, "data");
        Assert.False(Directory.Exists(Path.Combine(data, "copies")));
        Assert.False(Directory.Exists(Path.Combine(data, "gits")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(data, "index")));
    }
}
