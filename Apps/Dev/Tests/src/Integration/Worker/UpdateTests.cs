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
        await worker.Merge("c1");
        await worker.Merge("c3");
        string head = await Head(worker);
        Assert.Equal(["c1", "c3"], (await Count(worker, "c2", "never-worked-on"))["c2"].Order());
        Assert.Single(await Count(worker, "c2", "never-worked-on"));

        CheckpointResult updated = await worker.Update("c2");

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
        Assert.Null((await worker.Merge("c2")).Problem);
        Assert.Equal("d", await worker.Text(worker.Line(), "d.txt"));
        Assert.Equal("c", await worker.Text(worker.Line(), "c.txt"));
    }

    [Fact]
    public async Task AnUpdateWithNothingAfterItStillMerges()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt a");
        await worker.Do("c2", "write b.txt b");
        await worker.Merge("c1");
        await worker.Update("c2");

        MergeOutcome end = await worker.Merge("c2");

        Assert.Null(end.Problem);
        Assert.True(end.HasChanges);
        Assert.Equal("b", await worker.Text(worker.Line(), "b.txt"));
    }

    [Fact]
    public async Task AnUpdateWithConflictsLeftLeavesTheChangeAsItWas()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c1", "write a.txt first\\n");
        await worker.Do("c2", "write a.txt second\\n");
        await worker.Merge("c1");

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Update("c2", resolves: false));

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
        await worker.Merge("c1");

        await worker.Update("c2");

        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c2") });
        Assert.Equal(7000, files.Files.Single(file => file.Name == "big.bin").Size);
        Assert.DoesNotContain(files.Files, file => file.Name.EndsWith(".from-line", StringComparison.Ordinal));
        Assert.Empty((await Count(worker, "c2"))["c2"]);
    }

    [Fact]
    public async Task APinnedChangeStartsFromItsCommitHoweverFarTheLineHasGone()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c0", "write a.txt base\\n");
        await worker.Merge("c0");
        await Pin(worker, "c2");
        await worker.Do("c1", "write a.txt merged\\n\nwrite new.txt new");
        await worker.Merge("c1");

        // Recording it again moves nothing, and reading it needs no copy.
        await Pin(worker, "c2");
        Assert.Equal("base\n", await worker.Text(Unstarted("c2"), "a.txt"));
        Assert.Equal(["c1"], (await Count(worker, "c2"))["c2"]);

        await worker.Do("c2", "write b.txt b");

        FileList files = await worker.Send(new ListTree { Suite = worker.Suite, Tree = worker.Change("c2") });
        Assert.DoesNotContain(files.Files, file => file.Name == "new.txt");
        Assert.Equal("base\n", await worker.Text(worker.Change("c2"), "a.txt"));
        Assert.Equal(["c1"], (await Count(worker, "c2"))["c2"]);
    }

    [Fact]
    public async Task WorkTakenInFromElsewhereDoesNotUndoWhatWasMergedMeanwhile()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c0", "write a.txt base\\n");
        await worker.Merge("c0");
        await Pin(worker, "c2");
        await worker.Do("c1", "write a.txt merged\\n");
        await worker.Merge("c1");

        // A computer sends back whole files, altered from the commit it was given.
        string folder = worker.Folder("sent");
        await File.WriteAllTextAsync(Path.Combine(folder, "a.txt"), "mine\n");
        await worker.Send(new ApplyWork
        {
            Suite = worker.Suite,
            ChangeId = "c2",
            Product = worker.App,
            Folder = folder,
            Changed = [new() { Product = "app", Path = "a.txt", Sha256 = "", Size = 5 }],
            Deleted = [],
            Title = "Mine",
            Credits = [],
        });
        await worker.Merge("c2");

        string? merged = await worker.Text(worker.Line(), "a.txt");
        Assert.Contains("merged", merged);
        Assert.Contains("mine", merged);
    }

    [Fact]
    public async Task AChangeWithNoEditsIsBroughtToItsLineWithoutAnyAi()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c0", "write .gitignore out.log");
        await worker.Merge("c0");
        await Pin(worker, "unstarted");
        await worker.Do("talked", "run echo built > out.log");
        await worker.Do("c1", "write a.txt a");
        await worker.Merge("c1");
        string head = await Head(worker);

        Assert.True(await Move(worker, "unstarted"));
        Assert.True(await Move(worker, "talked"));

        Assert.Equal("a", await worker.Text(Unstarted("unstarted"), "a.txt"));
        Assert.Equal("a", await worker.Text(worker.Change("talked"), "a.txt"));
        IReadOnlyDictionary<string, IReadOnlyList<string>> lacking = await Count(worker, "unstarted", "talked");
        Assert.Empty(lacking["unstarted"]);
        Assert.Empty(lacking["talked"]);
        Assert.Equal(head, await Head(worker));

        // Its copy took the files, keeping what git ignores, and is worked on as before.
        await worker.Do("talked", "run cat a.txt out.log > seen.txt");
        Assert.Equal("abuilt\n", await worker.Text(worker.Change("talked"), "seen.txt"));
    }

    [Theory]
    [InlineData("write mine.txt mine")]
    [InlineData("write mine.txt mine\nfail")]
    public async Task AChangeWithEditsIsNotMoved(string work)
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c2", work);
        await worker.Do("c1", "write a.txt a");
        await worker.Merge("c1");

        Assert.False(await Move(worker, "c2"));

        Assert.Equal(["c1"], (await Count(worker, "c2"))["c2"]);
    }

    private static TreeRef Unstarted(string changeId)
        => new() { ProductId = "p1", ChangeId = changeId, LineId = "l1" };

    private static Task Pin(WorkerFixture worker, string changeId)
        => worker.Send(new PinChange { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeId = changeId });

    private static async Task<bool> Move(WorkerFixture worker, string changeId)
        => (await worker.Send(new MoveChange { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeId = changeId })).Moved;

    private static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> Count(WorkerFixture worker, params string[] changes)
        => (await worker.Send(new CountBehind { Suite = worker.Suite, ProductId = "p1", LineId = "l1", ChangeIds = changes })).Changes;

    private static async Task<string> Head(WorkerFixture worker)
        => (await worker.Send(new GetHead { Suite = worker.Suite, ProductId = "p1", LineId = "l1" })).Text;
}
