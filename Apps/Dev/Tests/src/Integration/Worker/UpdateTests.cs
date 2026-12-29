namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class UpdateTests
{
    [Fact]
    public async Task AnUpdateTakesInTheLineResolvingConflictsAndLeavesTheLineAlone()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt first\\n");
        await worker.Do("c2", "write a.txt second\\n\nwrite b.txt b");
        await worker.Do("c3", "write c.txt c");
        await worker.Do("c1", "Merge", JobKind.Merge);
        await worker.Do("c3", "Merge", JobKind.Merge);
        string head = await Head(worker);
        Assert.Equal(["c1", "c3"], (await Count(worker, "c2", "never-worked-on"))["c2"].Order());
        Assert.Single(await Count(worker, "c2", "never-worked-on"));

        WorkerEvent updated = await worker.Do("c2", "Update", JobKind.Update);

        Assert.Equal(WorkerEventKind.Completed, updated.Kind);
        Assert.True(updated.HasChanges);
        Assert.Equal(head, await Head(worker));
        Assert.Empty((await Count(worker, "c2"))["c2"]);
        string? merged = await worker.Text(worker.Change("c2"), "a.txt");
        Assert.Contains("first", merged);
        Assert.Contains("second", merged);
        Assert.DoesNotContain("<<<<<<<", merged);
        Assert.Equal("c", await worker.Text(worker.Change("c2"), "c.txt"));

        // What it shows as altered stays its own.
        ChangedFiles files = await worker.Send(new DiffChange { Suite = worker.Suite, ProductId = "p1", ChangeId = "c2", LineId = "l1" });
        Assert.Equal(["a.txt", "b.txt"], files.Files.Select(file => file.Path).Order());

        // And it goes on to merge, and to be worked on, as before.
        Assert.Equal(WorkerEventKind.Completed, (await worker.Do("c2", "write d.txt d")).Kind);
        Assert.Equal(WorkerEventKind.Completed, (await worker.Do("c2", "Merge", JobKind.Merge)).Kind);
        Assert.Equal("d", await worker.Text(worker.Line(), "d.txt"));
        Assert.Equal("c", await worker.Text(worker.Line(), "c.txt"));
    }

    [Fact]
    public async Task AnUpdateWithNothingAfterItStillMerges()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt a");
        await worker.Do("c2", "write b.txt b");
        await worker.Do("c1", "Merge", JobKind.Merge);
        await worker.Do("c2", "Update", JobKind.Update);

        WorkerEvent end = await worker.Do("c2", "Merge", JobKind.Merge);

        Assert.Equal(WorkerEventKind.Completed, end.Kind);
        Assert.True(end.HasChanges);
        Assert.Equal("b", await worker.Text(worker.Line(), "b.txt"));
    }

    [Fact]
    public async Task AnUpdateTheAiCannotResolveLeavesTheChangeAsItWas()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt first\\n");
        await worker.Do("c2", "write a.txt second\\n\nunresolvable");
        await worker.Do("c1", "Merge", JobKind.Merge);

        WorkerEvent failed = await worker.Do("c2", "Update", JobKind.Update);

        Assert.Equal(WorkerEventKind.Failed, failed.Kind);
        Assert.Equal("second\n", await worker.Text(worker.Change("c2"), "a.txt"));
        Assert.Equal(["c1"], (await Count(worker, "c2"))["c2"]);
    }

    [Fact]
    public async Task ABinaryFileInConflictIsChosenBetweenInAnUpdate()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        string rule = "write .gitattributes *.bin filter=lfs diff=lfs merge=lfs -text\n";
        await worker.Do("c1", rule + "run head -c 6000 /dev/zero > big.bin");
        await worker.Do("c2", rule + "run head -c 7000 /dev/zero > big.bin");
        await worker.Do("c1", "Merge", JobKind.Merge);

        Assert.Equal(WorkerEventKind.Completed, (await worker.Do("c2", "Update", JobKind.Update)).Kind);

        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c2") });
        Assert.Equal(7000, files.Files.Single(file => file.Name == "big.bin").Size);
        Assert.DoesNotContain(files.Files, file => file.Name.EndsWith(".from-line", StringComparison.Ordinal));
        Assert.Empty((await Count(worker, "c2"))["c2"]);
    }

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> Count(WorkerFixture worker, params string[] changes)
        => (await worker.Send(new CountBehind { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeIds = changes })).Changes;

    private static async Task<string> Head(WorkerFixture worker)
        => (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text;
}
