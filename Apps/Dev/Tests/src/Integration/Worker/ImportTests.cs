namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ImportTests
{
    private static readonly string rule = "*.bin filter=lfs diff=lfs merge=lfs -text\n";

    [Fact]
    public async Task OnlyTheFilesOfARepositoryAreImported()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        string source = await Source(worker);
        string head = (await Git(source, "rev-parse", "HEAD")).Trim();

        ImportResult result = await worker.Send(Request(worker, source));

        Assert.Equal(["vendor/other"], result.Submodules);
        Assert.Equal("kept\n", await worker.Text(worker.Line(), "a.txt"));
        Assert.Equal("ignored but tracked\n", await worker.Text(worker.Line(), "built.log"));
        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Line() });
        Assert.Equal([".gitattributes", ".gitignore", "a.txt", "big.bin", "built.log", "run.sh"], files.Files.Select(file => file.Name).Order(StringComparer.Ordinal));
        Assert.Equal(100_000, files.Files.Single(file => file.Name == "big.bin").Size);

        string repository = Path.Combine(worker.Suite.Location, "data", "repos", "p1.git");
        Assert.Single(Directory.GetFiles(Path.Combine(repository, "lfs", "objects"), "*", SearchOption.AllDirectories), file => new FileInfo(file).Length == 100_000);
        Assert.Equal("Import\nStart\n", await Git(repository, "log", "--format=%s", "lines/l1"));
        Assert.DoesNotContain(head, await Git(repository, "cat-file", "--batch-all-objects", "--batch-check"));
        Assert.Contains("100755", await Git(repository, "ls-tree", "lines/l1", "run.sh"));
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data", "imports", "p1")));

        // What was imported is worked on like anything else.
        WorkerEvent end = await worker.Do("c1", "run test \"$(stat -c %s big.bin)\" = 100000 && cp big.bin copy.bin");
        Assert.Equal(WorkerEventKind.Completed, end.Kind);
        Assert.StartsWith("version https://git-lfs", await Git(repository, "cat-file", "blob", "changes/c1:copy.bin"));
    }

    [Fact]
    public async Task ABranchCanBeNamed()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        string source = await Source(worker);

        await worker.Send(Request(worker, source) with { Branch = "other" });

        Assert.Equal("elsewhere\n", await worker.Text(worker.Line(), "other.txt"));
    }

    [Theory]
    [InlineData("missing", "", "")]
    [InlineData("empty", "", "The repository is empty.")]
    [InlineData("source", "nowhere", "The repository has no branch nowhere.")]
    public async Task WhatCannotBeImportedLeavesNothing(string name, string branch, string said)
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        await Source(worker);
        await Git(worker.Folder("empty"), "init", "--quiet");

        InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(Request(worker, Path.Combine(worker.Root, name)) with { Branch = branch }));

        Assert.Contains(said, refused.Message);
        Assert.DoesNotContain(worker.Root, refused.Message);
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data", "repos", "p1.git")));
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data", "imports", "p1")));
    }

    [Theory]
    [InlineData("ssh://git.example.com/a.git")]
    [InlineData("http://git.example.com/a.git")]
    [InlineData("https://user:secret@git.example.com/a.git")]
    [InlineData("/etc")]
    public async Task OnlyAPlainAddressIsFetched(string url)
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(Request(worker, "x") with { Url = url }));
    }

    [Fact]
    public async Task APrivateRepositoryIsReadWithItsToken()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        string source = await Source(worker);
        string served = worker.Folder("served");
        string hosted = Path.Combine(served, "team.git");
        await Git(served, "clone", "--quiet", "--bare", source, hosted);
        CopyFolder(Path.Combine(source, ".git", "lfs"), Path.Combine(hosted, "lfs"));
        await using GitServer server = await GitServer.Start(served, "token-of-mine");
        ImportRepository request = Request(worker, "x") with { Url = $"{server.Url}/team.git" };

        InvalidOperationException without = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(request));
        InvalidOperationException wrong = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(request with { Token = "another" }));
        await worker.Send(request with { Token = "token-of-mine" });

        Assert.Contains("access token", without.Message);
        Assert.Contains("access token", wrong.Message);
        Assert.DoesNotContain("another", wrong.Message);
        Assert.DoesNotContain("127.0.0.1", wrong.Message);
        Assert.Equal(100_000, (await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Line() })).Files.Single(file => file.Name == "big.bin").Size);
        string repository = Path.Combine(worker.Suite.Location, "data", "repos", "p1.git");
        Assert.Single(Directory.GetFiles(Path.Combine(repository, "lfs", "objects"), "*", SearchOption.AllDirectories), file => new FileInfo(file).Length == 100_000);
        Assert.DoesNotContain("token-of-mine", await File.ReadAllTextAsync(Path.Combine(repository, "config")));
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data", "imports", "p1")));
    }

    [Fact]
    public async Task OnTheServerGitAndLargeFilesGoOnlyThroughTheCheckedConnections()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        string source = await Source(worker);
        string served = worker.Folder("served");
        string hosted = Path.Combine(served, "team.git");
        await Git(served, "clone", "--quiet", "--bare", source, hosted);
        CopyFolder(Path.Combine(source, ".git", "lfs"), Path.Combine(hosted, "lfs"));
        await using GitServer server = await GitServer.Start(served, "token-of-mine");

        Mock<IPublicNetwork> tunnelled = Reaching();
        Mock<IPublicNetwork> downloaded = Reaching();
        HostMachine host = new(new ProcessRunner());
        Git git = new();
        Lfs lfs = new(git);
        LfsDownloader downloader = new(() => new SocketsHttpHandler
        {
            UseProxy = false,
            SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true },
            ConnectCallback = async (context, cancellation) => new System.Net.Sockets.NetworkStream(await downloaded.Object.Connect(context.DnsEndPoint.Host, context.DnsEndPoint.Port, cancellation), true),
        });
        Importer importer = new(git, lfs, new RepositoryStore(git), new WorkerOptions { Socket = "s", Data = worker.Data }, new IGuardedProxy.Factory(tunnelled.Object), downloader);
        SuiteSpace space = new SuiteDisk(host, TimeProvider.System).Space(worker.Suite);
        Directory.CreateDirectory(Path.Combine(space.Root, "repos"));

        await importer.Import(space, Request(worker, "x") with { Url = $"{server.Url}/team.git", Token = "token-of-mine" });

        Assert.Equal(100_000, (await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Line() })).Files.Single(file => file.Name == "big.bin").Size);
        Assert.Single(Directory.GetFiles(Path.Combine(space.Root, "repos", "p1.git", "lfs", "objects"), "*", SearchOption.AllDirectories), file => new FileInfo(file).Length == 100_000);
        foreach (Mock<IPublicNetwork> network in (Mock<IPublicNetwork>[])[tunnelled, downloaded])
        {
            network.Verify(item => item.Connect("127.0.0.1", new Uri(server.Url).Port, It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        }
    }

    [Fact]
    public async Task TryingAgainKeepsTheLargeFilesFetched()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        string source = await Source(worker);
        string store = Path.Combine(source, ".git", "lfs", "objects");
        string first = Assert.Single(Directory.GetFiles(store, "*", SearchOption.AllDirectories));
        await File.WriteAllBytesAsync(Path.Combine(source, "more.bin"), RandomNumberGenerator.GetBytes(50_000));
        await Git(source, "add", "more.bin");
        await Git(source, "commit", "--quiet", "-m", "More");
        string second = Assert.Single(Directory.GetFiles(store, "*", SearchOption.AllDirectories), file => file != first);
        string away = Path.Combine(worker.Root, "away");
        File.Move(second, away);
        ImportRepository request = Request(worker, source) with { FetchedId = "f1" };
        string data = Path.Combine(worker.Suite.Location, "data");

        InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(request));

        Assert.Contains("Not all", refused.Message);
        Assert.False(Directory.Exists(Path.Combine(data, "imports", "p1")));
        Assert.Equal(Path.GetFileName(first), Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(data, "fetched", "f1", "objects"), "*", SearchOption.AllDirectories))));

        // The first is no longer to be had, so that it can only come from what was kept.
        File.Move(away, second);
        File.Delete(first);
        await worker.Send(request with { ProductId = "p2" });

        Assert.Equal(new[] { first, second }.Select(file => Path.GetFileName(file)).Order(), Directory.GetFiles(Path.Combine(data, "repos", "p2.git", "lfs", "objects"), "*", SearchOption.AllDirectories).Select(file => Path.GetFileName(file)).Order());
        Assert.False(Directory.Exists(Path.Combine(data, "fetched", "f1")));
    }

    // Stands in for the internet, since a test's server is on this computer.
    private static Mock<IPublicNetwork> Reaching()
    {
        Mock<IPublicNetwork> network = new();
        network.Setup(item => item.Connect(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).Returns(async (string host, int port, CancellationToken cancellation) =>
        {
            System.Net.Sockets.Socket socket = new(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
            await socket.ConnectAsync(host, port, cancellation);
            return socket;
        });
        return network;
    }

    [Fact]
    public async Task AnImportIsStoppedWhereverItIs()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        using System.Net.Sockets.TcpListener silent = new(IPAddress.Loopback, 0);
        silent.Start();
        ImportRepository request = Request(worker, "x") with { Url = $"https://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}/a.git", Token = "secret" };
        Task<ImportResult> import = worker.Send(request);
        using System.Net.Sockets.TcpClient asked = await silent.AcceptTcpClientAsync();

        await worker.Send(new CancelImport { ProductId = "p1" });

        InvalidOperationException stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => import);
        Assert.Contains("cancelled", stopped.Message);
        Assert.False(Directory.Exists(Path.Combine(worker.Suite.Location, "data", "imports", "p1")));

        // One that was cancelled before it started never does.
        await worker.Send(new CancelImport { ProductId = "p2" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(request with { ProductId = "p2" }));
    }

    private static ImportRepository Request(WorkerFixture worker, string source)
        => new() { Suite = worker.Suite, ProductId = "p1", LineId = "l1", Url = new Uri(Path.GetFullPath(source, worker.Root)).AbsoluteUri };

    // A repository with a branch, a Git LFS file, an ignored but tracked file, an executable and a submodule.
    private static async Task<string> Source(WorkerFixture worker)
    {
        string source = worker.Folder("source");
        await Git(source, "init", "--quiet", "--initial-branch=main");
        await File.WriteAllTextAsync(Path.Combine(source, ".gitattributes"), rule);
        await File.WriteAllTextAsync(Path.Combine(source, ".gitignore"), "*.log\n");
        await File.WriteAllTextAsync(Path.Combine(source, "a.txt"), "kept\n");
        await File.WriteAllTextAsync(Path.Combine(source, "built.log"), "ignored but tracked\n");
        await File.WriteAllBytesAsync(Path.Combine(source, "big.bin"), RandomNumberGenerator.GetBytes(100_000));
        await File.WriteAllTextAsync(Path.Combine(source, "run.sh"), "true\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Combine(source, "run.sh"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await File.WriteAllTextAsync(Path.Combine(source, ".gitmodules"), "[submodule \"other\"]\n\tpath = vendor/other\n\turl = https://example.com/other.git\n");
        await Git(source, "add", "-A", "-f");
        await Git(source, "update-index", "--add", "--cacheinfo", "160000,1111111111111111111111111111111111111111,vendor/other");
        await Git(source, "commit", "--quiet", "-m", "Made elsewhere");
        await Git(source, "switch", "--quiet", "-c", "other");
        await File.WriteAllTextAsync(Path.Combine(source, "other.txt"), "elsewhere\n");
        await Git(source, "add", "other.txt");
        await Git(source, "commit", "--quiet", "-m", "Elsewhere");
        await Git(source, "switch", "--quiet", "main");
        return source;
    }

    private static void CopyFolder(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private static async Task<string> Git(string folder, params string[] arguments)
    {
        ProcessStartInfo start = new("git") { RedirectStandardOutput = true, WorkingDirectory = folder };
        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";

        foreach (string argument in (string[])["-c", "user.name=Source Author", "-c", "user.email=author@example.test", "-c", "filter.lfs.clean=git-lfs clean -- %f", "-c", "filter.lfs.smudge=cat", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start)!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)}");
        return output;
    }
}
