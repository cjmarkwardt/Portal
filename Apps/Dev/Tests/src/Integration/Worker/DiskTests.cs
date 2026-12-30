namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class DiskTests
{
    private readonly string tracked = "write .gitattributes *.bin filter=lfs diff=lfs merge=lfs -text\n";

    [Fact]
    public async Task AMergedChangeIsOneCommitOnItsLine()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt one");
        await worker.Do("c1", "write b.txt two");

        await Merge(worker, "c1");

        string parents = await Git(worker, "log", "-1", "--format=%P", "refs/heads/lines/l1");
        Assert.Single(parents.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal("2", (await Git(worker, "rev-list", "--count", "refs/heads/lines/l1")).Trim());
    }

    [Fact]
    public async Task ANewChangeStartsFromWhatTheLastMergedOneLeft()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write .gitignore cache.bin\nwrite a.txt one\nrun echo built > cache.bin\nrun echo stray > stray.txt\nrun rm stray.txt");
        await Merge(worker, "c1");
        await worker.Send(new DeleteCopy { Suite = worker.Suite, ChangeId = "c1" });

        await worker.Do("c2", "run cat cache.bin a.txt > seen.txt");

        Assert.Equal("built\none", await worker.Text(worker.Change("c2"), "seen.txt"));
        ChangedFiles diff = await worker.Send(new DiffChange { Suite = worker.Suite, ProductId = "p1", ChangeId = "c2", LineId = "l1" });
        Assert.Equal(["seen.txt"], diff.Files.Select(file => file.Path));
    }

    [Fact]
    public async Task AnIdleChangeGivesUpItsCopyAndGetsItAgain()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt kept");
        string copies = Path.Combine(worker.Suite.Location, "data", "copies", "c1");
        Assert.True(Directory.Exists(copies));

        CopyFreed freed = await worker.Send(new FreeCopy { Suite = worker.Suite, ChangeId = "c1" });

        Assert.True(freed.IsFreed);
        Assert.False(Directory.Exists(copies));
        Assert.Equal("kept", await worker.Text(worker.Change("c1"), "a.txt"));
        await worker.Do("c1", "run cat a.txt > again.txt");
        Assert.Equal("kept", await worker.Text(worker.Change("c1"), "again.txt"));
    }

    [Fact]
    public async Task TidyingFreesTheCopyOfAChangeIdleForTwoWeeks()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt idle");
        await worker.Do("c2", "write b.txt used");
        string data = Path.Combine(worker.Suite.Location, "data");
        File.SetLastWriteTimeUtc(Path.Combine(data, "gits", "c1", "dev-used"), DateTime.UtcNow.AddDays(-15));

        await worker.Send(new TidySuite { Suite = worker.Suite, Keep = new Dictionary<string, IReadOnlyList<string>>() });

        Assert.False(Directory.Exists(Path.Combine(data, "copies", "c1")));
        Assert.True(Directory.Exists(Path.Combine(data, "copies", "c2")));
        Assert.Equal("idle", await worker.Text(worker.Change("c1"), "a.txt"));
    }

    [Fact]
    public async Task FilesAreListedAndReadFromTheSuiteWithoutCopies()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", tracked + "write a.txt words\nrun head -c 200000 /dev/urandom > big.bin\nwrite run.sh true\nrun chmod +x run.sh");
        ListSources ask = new() { Suite = worker.Suite, Sources = [new TreeSource { Name = "app", Tree = worker.Change("c1") }] };

        SourceListing listing = await worker.Send(ask);
        SourceListing again = await worker.Send(ask);

        Assert.Equal([".gitattributes", "a.txt", "big.bin", "run.sh"], listing.Files.Select(file => file.File.Path).Order(StringComparer.Ordinal));
        Assert.Equal(listing.Files.Select(file => file.File), again.Files.Select(file => file.File));
        Assert.True(listing.Files.Single(file => file.File.Path == "run.sh").File.IsExecutable);
        Assert.True(listing.Files.Single(file => file.File.Path == "big.bin").IsLfs);

        foreach (StoredSource file in listing.Files)
        {
            byte[] content = await worker.Read(new ReadSource { Suite = worker.Suite, ProductId = file.ProductId, Object = file.Object, IsLfs = file.IsLfs });
            Assert.Equal(file.File.Size, content.Length);
            Assert.Equal(file.File.Sha256, Convert.ToHexStringLower(SHA256.HashData(content)));
        }
    }

    [Fact]
    public async Task ABackupSharesLargeFilesWithTheOneBefore()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", tracked + "run head -c 200000 /dev/urandom > big.bin");
        string first = worker.Folder("first");
        string second = worker.Folder("second");

        await worker.Send(new BackUpSuite { Suite = worker.Suite, Destination = first });
        await worker.Send(new BackUpSuite { Suite = worker.Suite, Destination = second, Previous = first });

        Assert.Equal(await Inode(Large(first)), await Inode(Large(second)));
    }

    [Fact]
    public async Task TidyingKeepsWhatIsUsedAndRemovesWhatNothingReaches()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", tracked + "run head -c 200000 /dev/urandom > big.bin");
        string store = Path.Combine(worker.Suite.Location, "data", "repos", "p1.git", "lfs", "objects");
        string orphan = Path.Combine(store, "ab", "cd", new string('a', 64));
        Directory.CreateDirectory(Path.GetDirectoryName(orphan)!);
        await File.WriteAllTextAsync(orphan, "nothing points here");
        File.SetLastWriteTimeUtc(orphan, DateTime.UtcNow.AddDays(-30));

        await worker.Send(new TidySuite { Suite = worker.Suite, Keep = new Dictionary<string, IReadOnlyList<string>>() });

        Assert.False(File.Exists(orphan));
        Assert.Single(Directory.GetFiles(store, "*", SearchOption.AllDirectories));
        Assert.Equal(200000, (await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c1") })).Files.Single(file => file.Name == "big.bin").Size);
    }

    [Fact]
    public async Task AScriptIsRestoredAndBuiltInStepsWithinTheTimeAllowed()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write hello.cs Console.WriteLine(\"hello\");");

        await worker.Send(Script(worker, "run1"));
        WorkerEvent end = await worker.End("run1");

        Assert.True(end.Success, end.Text);
        Assert.Equal(["Restoring packages", "Building", "Running"], worker.Events.Where(item => item.JobId == "run1" && item.Kind == WorkerEventKind.Step).Select(item => item.Text));
        Assert.Contains("hello", string.Concat(worker.Events.Where(item => item.JobId == "run1" && item.Kind == WorkerEventKind.Output).Select(item => item.Text)));
    }

    [Fact]
    public async Task ABuildThatTakesTooLongIsStopped()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(buildLimit: TimeSpan.FromMilliseconds(200));
        await worker.Do("c1", "write hello.cs Console.WriteLine(\"hello\");");

        await worker.Send(Script(worker, "run1"));
        WorkerEvent end = await worker.End("run1");

        Assert.False(end.Success);
        Assert.Contains("took too long", end.Text);
    }

    private static RunScript Script(WorkerFixture worker, string jobId)
        => worker.Script(jobId, "hello.cs", "Console.WriteLine(\"hello\");");

    private static async Task Merge(WorkerFixture worker, string changeId)
        => Assert.Null((await worker.Merge(changeId)).Problem);

    private static string Large(string backup)
        => Directory.GetFiles(Path.Combine(backup, "repos", "p1.git", "lfs", "objects"), "*", SearchOption.AllDirectories).Single();

    private static async Task<string> Inode(string file)
        => await Run("stat", ["-c", "%i", file]);

    private static Task<string> Git(WorkerFixture worker, params string[] arguments)
        => Run("git", [$"--git-dir={Path.Combine(worker.Suite.Location, "data", "repos", "p1.git")}", .. arguments]);

    private static async Task<string> Run(string command, string[] arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo(command, arguments) { RedirectStandardOutput = true })!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        return output.Trim();
    }
}
