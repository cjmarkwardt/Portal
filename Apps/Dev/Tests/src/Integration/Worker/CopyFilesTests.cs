namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>A copy looked at while work goes on in it.</summary>
public sealed class CopyFilesTests
{
    [Fact]
    public async Task LookingAtWorkUnderWayCommitsItsFilesBesideTheChange()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        StartJob job = worker.Work("c1", "write early.txt one\nstatus going\nsleep 3\nwrite late.txt two");
        await worker.Send(job);
        await worker.Until(item => item.Text == "going");

        CheckpointResult look = await worker.Send(new Checkpoint { Suite = worker.Suite, ProductId = "p1", ChangeId = "c1", Title = "Look", IsUnderWay = true });

        Assert.True(look.HasChanges);
        Assert.Equal("one", await worker.Text(new() { ProductId = "p1", Commit = look.Commit }, "early.txt"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Change("c1"), "early.txt"));
        Assert.Equal(WorkerEventKind.Completed, (await worker.End(job.JobId)).Kind);
        Assert.Equal("two", await worker.Text(worker.Change("c1"), "late.txt"));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public async Task FilesThatNeverReachedDevStayForTheNextWorkUnlessDevHasOthers(bool keeps, bool isMoved, bool isKept)
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c0", "write base.txt 0");
        string start = (await worker.Merge("c0")).Commit!;
        ProductSource given = worker.App with { Commit = start };
        StartJob cut = worker.Work("c1", "write early.txt one\nstatus going\nsleep 30", product: given);
        await worker.Send(cut);
        await worker.Until(item => item.Text == "going");
        await worker.Send(new CancelJob { JobId = cut.JobId });
        if (isMoved)
        {
            await worker.Do("c2", "write other.txt 2");
            given = given with { Commit = (await worker.Merge("c2")).Commit };
        }

        StartJob next = worker.Work("c1", "write late.txt two", product: given) with { KeepsUnsent = keeps };
        await worker.Send(next);
        await worker.End(next.JobId);

        Exception? missing = await Record.ExceptionAsync(() => worker.Text(worker.Change("c1"), "early.txt"));
        Assert.Equal((isKept, "two"), (missing is null, await worker.Text(worker.Change("c1"), "late.txt")));
    }
}
