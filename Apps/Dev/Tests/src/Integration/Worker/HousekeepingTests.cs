namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>
/// Tidying and backups of a server's suite, which handle only what is new.
/// </summary>
public sealed class HousekeepingTests
{
    private readonly string rule = "*.bin filter=lfs diff=lfs merge=lfs -text\n";

    [Fact]
    public async Task TidyingPacksOnlyWhatIsNew()
    {
        await using WorkerFixture worker = await Start();
        await Apply(worker, "c1", ("large.txt", Convert.ToHexString(RandomNumberGenerator.GetBytes(400_000))));
        await Tidy(worker);
        await Tidy(worker);
        string large = Largest(worker);
        Assert.Equal(0, await Loose(worker));
        string[] before = State(worker);

        await Tidy(worker);
        Assert.Equal(before, State(worker));

        await Apply(worker, "c2", ("small.txt", "small\n"));
        await Tidy(worker);

        Assert.Equal(0, await Loose(worker));
        Assert.InRange(Packs(worker).Length, 2, 4);
        Assert.Contains(large, Packs(worker));
    }

    [Theory]
    [InlineData(400_000, false)]
    [InlineData(40_000, true)]
    public async Task WhatNothingReachesGoesOnceItIsAQuarter(int size, bool isKept)
    {
        await using WorkerFixture worker = await Start();
        await Apply(worker, "c1", ("a.txt", Convert.ToHexString(RandomNumberGenerator.GetBytes(400_000))));
        string orphan = Path.Combine(worker.Root, "orphan");
        await File.WriteAllBytesAsync(orphan, RandomNumberGenerator.GetBytes(size));
        string blob = (await Git(worker, "hash-object", "-w", orphan)).Trim();

        await Tidy(worker);

        Assert.Equal(isKept, (await Git(worker, "cat-file", "--batch-all-objects", "--batch-check=%(objectname)")).Contains(blob, StringComparison.Ordinal));
        Assert.NotNull(await worker.Text(worker.Change("c1"), "a.txt"));
        await Git(worker, "fsck", "--full");
    }

    [Fact]
    public async Task WhatACopyMayStillUseIsOnlySetAside()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt a");
        string orphan = Path.Combine(worker.Root, "orphan");
        await File.WriteAllBytesAsync(orphan, RandomNumberGenerator.GetBytes(400_000));
        string blob = (await Git(worker, "hash-object", "-w", orphan)).Trim();

        await Tidy(worker);

        Assert.Equal("blob", (await Git(worker, "cat-file", "-t", blob)).Trim());
        Assert.Single(Directory.GetFiles(Path.Combine(Repository(worker), "objects", "pack"), "*.mtimes"));
        string[] packs = Packs(worker);
        await Tidy(worker);
        Assert.Equal(packs.Order(), Packs(worker).Order());
        await worker.Do("c1", "run cat a.txt > b.txt");
        Assert.Equal("a", await worker.Text(worker.Change("c1"), "b.txt"));
    }

    [Fact]
    public async Task LargeFilesGoWithTheLastStateThatNamesThem()
    {
        await using WorkerFixture worker = await Start();
        string first = await ApplyLarge(worker, "c1", "one.bin");
        string second = await ApplyLarge(worker, "c1", "one.bin");
        string other = await ApplyLarge(worker, "c2", "two.bin");
        string recent = await ApplyLarge(worker, "c2", "three.bin");
        Age(worker, first, second, other);
        await Tidy(worker);
        Assert.Equal(new[] { first, second, other, recent }.Order(), Large(worker));
        string states = Path.Combine(Repository(worker), "dev", "states");
        string remembered = await File.ReadAllTextAsync(states);
        Assert.Equal(1, remembered.Split(first).Length - 1);

        // Nothing new is nothing to remember, and nothing gone nothing to look for.
        DateTime written = File.GetLastWriteTimeUtc(states);
        await Tidy(worker);
        Assert.Equal(written, File.GetLastWriteTimeUtc(states));

        // A merge leaves one commit, so what the change had before is no longer named.
        Assert.Null((await worker.Merge("c1")).Problem);
        await Tidy(worker);
        Assert.Equal(new[] { second, other, recent }.Order(), Large(worker));

        await worker.Send(new DeleteCopy { Suite = worker.Suite, ChangeId = "c2" });
        await Tidy(worker);
        Assert.Equal(new[] { second, recent }.Order(), Large(worker));

        // It stays two weeks for work under way, and is found a week after the last look at the latest.
        Age(worker, recent);
        File.SetLastWriteTimeUtc(Path.Combine(Repository(worker), "dev", "swept"), DateTime.UtcNow.AddDays(-8));
        await Tidy(worker);
        Assert.Equal([second], Large(worker));
        Assert.DoesNotContain(other, await File.ReadAllTextAsync(states));
    }

    [Fact]
    public async Task TheStatesKeptForAChangeGoWhenItEnds()
    {
        await using WorkerFixture worker = await Start();
        await Apply(worker, "c1", ("a.txt", "a\n"));
        await Apply(worker, "c2", ("b.txt", "b\n"));
        await Apply(worker, "c3", ("c.txt", "c\n"));

        foreach (string change in (string[])["c1", "c2", "c3"])
        {
            await Git(worker, "update-ref", $"refs/looking/{change}", $"refs/heads/changes/{change}");
            await worker.Send(new PrepareUpdate { Suite = worker.Suite, ChangeId = change, Product = worker.App, Prompt = "", Title = "Change", IsMerge = false, Credits = [] });
        }

        Assert.Null((await worker.Merge("c1")).Problem);
        await worker.Send(new AbortUpdate { Suite = worker.Suite, ChangeId = "c2" });
        await worker.Send(new DeleteCopy { Suite = worker.Suite, ChangeId = "c3" });

        Assert.Equal(["refs/heads/changes/c1", "refs/heads/changes/c2", "refs/heads/lines/l1", "refs/looking/c2", "refs/merged/c1", "refs/pushed/c2"], await References(worker));

        // What was left by one that ended before is removed by tidying.
        await Git(worker, "update-ref", "refs/looking/c3", "refs/heads/lines/l1");
        await Git(worker, "update-ref", "refs/looking/c1", "refs/heads/lines/l1");
        await Git(worker, "update-ref", "refs/updating/c2", "refs/heads/lines/l1");
        await Tidy(worker);
        Assert.Equal(["refs/heads/changes/c1", "refs/heads/changes/c2", "refs/heads/lines/l1", "refs/looking/c2", "refs/merged/c1", "refs/pushed/c2"], await References(worker));
    }

    [Fact]
    public async Task ABackupSharesPacksWithTheOneBeforeAndGoesOnFromWhatWasCutOff()
    {
        await using WorkerFixture worker = await Start();
        string large = await ApplyLarge(worker, "c1", "one.bin");
        await Tidy(worker);
        string first = worker.Folder("first");
        await worker.Send(new BackUpSuite { Suite = worker.Suite, Destination = first });
        await Apply(worker, "c2", ("a.txt", "a\n"));
        string second = worker.Folder("second");
        string cut = Path.Combine(second, "repos", "p1.git");
        string gone = Path.Combine(second, "repos", "p2.git", "objects");
        Directory.CreateDirectory(Path.Combine(cut, "objects", "pack"));
        Directory.CreateDirectory(gone);
        await File.WriteAllTextAsync(Path.Combine(cut, "objects", "pack", "pack-x.pack.partial"), "cut");
        await File.WriteAllTextAsync(Path.Combine(cut, "packed-refs"), "cut");

        await worker.Send(new BackUpSuite { Suite = worker.Suite, Destination = second, Previous = first });

        string pack = Path.Combine("repos", "p1.git", "objects", "pack", Largest(worker));
        Assert.Equal(await Inode(Path.Combine(first, pack)), await Inode(Path.Combine(second, pack)));
        string content = Path.Combine("repos", "p1.git", "lfs", "objects", large[..2], large[2..4], large);
        Assert.Equal(await Inode(Path.Combine(first, content)), await Inode(Path.Combine(second, content)));
        Assert.Empty(Directory.GetFiles(second, "*.partial", SearchOption.AllDirectories));
        Assert.False(Directory.Exists(Path.Combine(second, "repos", "p2.git")));
        Assert.Equal(await Run("git", $"--git-dir={Repository(worker)}", "for-each-ref"), await Run("git", $"--git-dir={cut}", "for-each-ref"));
        await Run("git", $"--git-dir={cut}", "fsck", "--full");
    }

    [Fact]
    public async Task ARestoreWritesOnlyWhatDiffers()
    {
        await using WorkerFixture worker = await Start();
        string large = await ApplyLarge(worker, "c1", "one.bin");
        await Tidy(worker);
        string backup = worker.Folder("backup");
        await worker.Send(new BackUpSuite { Suite = worker.Suite, Destination = backup });
        string references = await Git(worker, "for-each-ref");
        string pack = Path.Combine(Repository(worker), "objects", "pack", Largest(worker));
        string had = await Inode(pack);
        string later = await ApplyLarge(worker, "c1", "one.bin");
        await Apply(worker, "c2", ("a.txt", "a\n"));
        File.Delete(Content(worker, large));

        await worker.Send(new RestoreSuiteData { Suite = worker.Suite, Source = backup });

        Assert.Equal(references, await Git(worker, "for-each-ref"));
        Assert.Equal(had, await Inode(pack));
        Assert.Equal([large], Large(worker));
        Assert.NotEqual(later, large);
        Assert.Equal(0, await Loose(worker));
        await Git(worker, "fsck", "--full");
        await Apply(worker, "c2", ("a.txt", "again\n"));
        await Tidy(worker);
        Assert.Equal("again\n", await worker.Text(worker.Change("c2"), "a.txt"));
    }

    private static Task<WorkerFixture> Start()
        => WorkerFixture.Start(isDirect: false, isRunner: false);

    private static async Task Tidy(WorkerFixture worker)
    {
        File.Delete(Path.Combine(worker.Suite.Location, "data", "tidied"));
        await worker.Send(new TidySuite { Suite = worker.Suite });
    }

    private static Task Apply(WorkerFixture worker, string changeId, params (string Path, string? Text)[] files)
        => worker.Apply(changeId, files);

    private async Task<string> ApplyLarge(WorkerFixture worker, string changeId, string path)
    {
        string text = Convert.ToHexString(RandomNumberGenerator.GetBytes(3000));
        await Apply(worker, changeId, (".gitattributes", rule), (path, text));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    private static string Repository(WorkerFixture worker)
        => Path.Combine(worker.Suite.Location, "data", "repos", "p1.git");

    private static string Content(WorkerFixture worker, string id)
        => Path.Combine(Repository(worker), "lfs", "objects", id[..2], id[2..4], id);

    private static void Age(WorkerFixture worker, params string[] ids)
    {
        foreach (string id in ids)
        {
            File.SetLastWriteTimeUtc(Content(worker, id), DateTime.UtcNow.AddDays(-20));
        }
    }

    private static string[] Large(WorkerFixture worker)
        => [.. Directory.GetFiles(Path.Combine(Repository(worker), "lfs", "objects"), "*", SearchOption.AllDirectories).Select(file => Path.GetFileName(file)).Order()];

    private static string[] Packs(WorkerFixture worker)
        => [.. Directory.GetFiles(Path.Combine(Repository(worker), "objects", "pack"), "*.pack").Select(file => Path.GetFileName(file))];

    private static string Largest(WorkerFixture worker)
        => Packs(worker).MaxBy(pack => new FileInfo(Path.Combine(Repository(worker), "objects", "pack", pack)).Length)!;

    private static string[] State(WorkerFixture worker)
        => [.. Directory.GetFiles(Repository(worker), "*", SearchOption.AllDirectories).Order().Select(file => $"{file} {File.GetLastWriteTimeUtc(file):O}")];

    private static async Task<int> Loose(WorkerFixture worker)
        => int.Parse((await Git(worker, "count-objects")).Split(' ')[0], CultureInfo.InvariantCulture);

    private static async Task<string[]> References(WorkerFixture worker)
        => (await Git(worker, "for-each-ref", "--format=%(refname)")).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private static Task<string> Git(WorkerFixture worker, params string[] arguments)
        => Run("git", [$"--git-dir={Repository(worker)}", .. arguments]);

    private static Task<string> Inode(string file)
        => Run("stat", "-c", "%i", file);

    private static async Task<string> Run(string command, params string[] arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo(command, arguments) { RedirectStandardOutput = true })!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        return output;
    }
}
