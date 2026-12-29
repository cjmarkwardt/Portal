namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class MergeTests
{
    [Fact]
    public async Task AMergeLandsWithItsContributorsAndAConflictKeepsBothSides()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt first\\n");
        await worker.Do("c2", "write a.txt second\\n\nwrite b.txt b");

        WorkerEvent first = await worker.Do("c1", "Merge", JobKind.Merge);
        WorkerEvent second = await worker.Do("c2", "Merge", JobKind.Merge);

        Assert.Equal(WorkerEventKind.Completed, first.Kind);
        Assert.Equal(WorkerEventKind.Completed, second.Kind);
        string? merged = await worker.Text(worker.Line(), "a.txt");
        Assert.Contains("first", merged);
        Assert.Contains("second", merged);
        Assert.DoesNotContain("<<<<<<<", merged);
        Assert.Equal("b", await worker.Text(worker.Line(), "b.txt"));
        string log = await Git(worker, "log", "--format=%an <%ae>%n%B", "lines/l1");
        Assert.Contains("Ada <ada@example.com>", log);
        Assert.Contains("Co-authored-by: Ben <ben@example.com>", log);
        Assert.NotEmpty((await worker.Send(new DiffChange { Suite = worker.Suite, ProductId = "p1", ChangeId = "c2", LineId = "l1" })).Files);

        // The server deletes the copy of a merged change, and what it did stays to be seen.
        await worker.Send(new DeleteCopy { Suite = worker.Suite, ChangeId = "c2" });
        Assert.Contains((await worker.Send(new DiffChange { Suite = worker.Suite, ProductId = "p1", ChangeId = "c2", LineId = "l1" })).Files, file => file.Path == "b.txt");
    }

    [Fact]
    public async Task AMergeTheAiCannotResolveLandsNothing()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt first\\n");
        await worker.Do("c2", "write a.txt second\\n\nunresolvable");
        await worker.Do("c1", "Merge", JobKind.Merge);
        string head = (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text;

        WorkerEvent failed = await worker.Do("c2", "Merge", JobKind.Merge);

        Assert.Equal(WorkerEventKind.Failed, failed.Kind);
        Assert.Equal(head, (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text);
        Assert.Equal("second\n", await worker.Text(worker.Change("c2"), "a.txt"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABinaryFileIsChosenBetweenInAConflictWhetherOrNotGitLfsKeepsIt(bool isTracked)
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        string rule = isTracked ? "write .gitattributes *.bin filter=lfs diff=lfs merge=lfs -text\n" : "";
        await worker.Do("c1", rule + "run head -c 6000000 /dev/zero > big.bin");
        await worker.Do("c2", rule + "run head -c 7000000 /dev/zero > big.bin");

        // Git holds only a pointer when the rules say so, however large the file is when they do not.
        int blob = int.Parse((await Git(worker, "cat-file", "-s", "changes/c1:big.bin")).Trim(), CultureInfo.InvariantCulture);
        Assert.Equal(isTracked, blob < 200);
        string store = Path.Combine(worker.Suite.Location, "data", "repos", "p1.git", "lfs", "objects");
        Assert.Equal(isTracked, Directory.Exists(store) && Directory.GetFiles(store, "*", SearchOption.AllDirectories).Any(file => new FileInfo(file).Length == 6000000));

        Assert.Equal(WorkerEventKind.Completed, (await worker.Do("c1", "Merge", JobKind.Merge)).Kind);
        StartJob merge = worker.Work("c2", "Merge", JobKind.Merge);
        await worker.Send(merge);
        WorkerEvent end = await worker.End(merge.JobId);

        // The stand-in chooses nothing, so the change's own version stands.
        Assert.Equal(WorkerEventKind.Completed, end.Kind);
        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Line() });
        Assert.Equal(7000000, files.Files.Single(file => file.Name == "big.bin").Size);
        Assert.DoesNotContain(files.Files, file => file.Name.EndsWith(".from-line", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASmallBinaryFileInConflictIsNotHandedOverAsText()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "run printf '\\000\\377\\376one' > icon.dat");
        await worker.Do("c2", "run printf '\\000\\377\\376second' > icon.dat");
        Assert.Equal(WorkerEventKind.Completed, (await worker.Do("c1", "Merge", JobKind.Merge)).Kind);

        Assert.Equal(WorkerEventKind.Completed, (await worker.Do("c2", "Merge", JobKind.Merge)).Kind);

        // The stand-in rewrites as text the files it is told have markers, which would change these bytes.
        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Line() });
        Assert.Equal(9, files.Files.Single(file => file.Name == "icon.dat").Size);
    }

    private static async Task<string> Git(WorkerFixture worker, params string[] arguments)
    {
        System.Diagnostics.ProcessStartInfo start = new("git") { RedirectStandardOutput = true };
        start.ArgumentList.Add($"--git-dir={Path.Combine(worker.Suite.Location, "data", "repos", "p1.git")}");

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)!;
        string output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output;
    }
}
