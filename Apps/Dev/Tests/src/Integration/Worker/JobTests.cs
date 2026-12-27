namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class JobTests
{
    [Fact]
    public async Task FailuresLimitsAndCompatibilityAreReported()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();

        Assert.Equal("broken thing", (await worker.Do("c1", "fail broken thing")).Text);
        WorkerEvent limit = await worker.Do("c2", "limit 60");
        Assert.Equal(WorkerEventKind.LimitReached, limit.Kind);
        Assert.NotNull(limit.ResetsAt);
        Assert.EndsWith("COMPATIBILITY: major", (await worker.Do("c3", "compat major")).Text);
    }

    [Fact]
    public async Task TitlesAndSummariesAreWrittenWithoutACopy()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();

        Assert.Equal("The list does not sort", (await worker.Do("c1", "Write a title.\n\nThe list does not sort\nMore", JobKind.Title)).Text);
        await worker.Do("c2", "Add a button\nsay ok");
        Assert.Contains("Add a button", (await worker.Do("c2", "Summarize", JobKind.Summary)).Text);
    }

    [Fact]
    public async Task APromptSentToRunningWorkJoinsIt()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        StartJob job = worker.Work("c1", "status going\nsleep 1");
        await worker.Send(job);
        await worker.Until(item => item.Text == "going");

        await worker.Send(new SendToJob { JobId = job.JobId, Text = "write joined.txt yes" });

        Assert.Equal(WorkerEventKind.Completed, (await worker.End(job.JobId)).Kind);
        Assert.Equal("yes", await worker.Text(worker.Change("c1"), "joined.txt"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WorkCanBePaused(bool isHard)
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        StartJob job = worker.Work("c1", "status going\nsleep 2\nwrite late.txt no");
        await worker.Send(job);
        await worker.Until(item => item.Text == "going");

        await worker.Send(new PauseJob { JobId = job.JobId, Hard = isHard });

        Assert.Equal(WorkerEventKind.Paused, (await worker.End(job.JobId)).Kind);
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Text(worker.Change("c1"), "late.txt"));
    }

    [Fact]
    public async Task WorkWaitsForAFreePlaceAndCanBeCancelled()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Send(new Configure { Settings = new WorkerSettings { MaxConcurrent = 1 } });
        StartJob slow = worker.Work("c1", "status going\nsleep 60");
        StartJob next = worker.Work("c2", "write a.txt a");
        await worker.Send(slow);
        await worker.Until(item => item.Text == "going");
        await worker.Send(next);

        WorkerEvent queued = await worker.Until(item => item.JobId == next.JobId && item.Kind == WorkerEventKind.Queued);
        Assert.Equal(1, queued.Position);
        ResourceUse use = await worker.Send(new GetSuiteResources { Suite = worker.Suite });
        Assert.Equal((1, 1), (use.RunningWork, use.QueuedWork));
        Assert.Equal(2, (await worker.Send(new GetStatus())).JobIds.Count);

        await worker.Send(new CancelJob { JobId = slow.JobId });

        Assert.Equal(WorkerEventKind.Completed, (await worker.End(next.JobId)).Kind);
        Assert.Empty((await worker.Send(new GetStatus())).JobIds);
        Assert.DoesNotContain(worker.Events, item => item.JobId == slow.JobId && item.Kind is WorkerEventKind.Completed or WorkerEventKind.Failed);
    }

    [Fact]
    public async Task InterruptedWorkGoesOnAfterARestartAndScriptsAreNotRunAgain()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c0", "write slow.cs System.Threading.Thread.Sleep(60000);");
        await worker.Send(worker.Work("c0", "Merge", JobKind.Merge) with { JobId = "merge1" });
        await worker.End("merge1");
        StartJob work = worker.Work("c1", "write one.txt 1\nstatus going\nsleep 3\nwrite two.txt 2");
        await worker.Send(work);
        await worker.Until(item => item.Text == "going");
        await worker.Send(new RunScript { JobId = "script1", Suite = worker.Suite, Product = worker.App, Tree = worker.Line(), Script = "slow.cs", LineName = "app", OutputFolder = worker.Folder("out") });
        await worker.Until(item => item.JobId == "script1" && item.Kind == WorkerEventKind.Started);
        long last = worker.Events[^1].Number;

        await worker.Stop();
        await worker.Run();

        WorkerEvent script = await worker.End("script1");
        Assert.False(script.Success);
        Assert.Contains("restarted", script.Text);
        Assert.Equal(WorkerEventKind.Completed, (await worker.End(work.JobId)).Kind);
        Assert.True(script.Number > last);
        Assert.Equal("2", await worker.Text(worker.Change("c1"), "two.txt"));
    }

    [Fact]
    public async Task ARequestThatIsNotOneIsRefused()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(new Transcribe { AudioPath = "/nothing" }));

        Assert.Contains("\"error\"", error.Message);
        Assert.False((await worker.Send(new GetStatus())).IsIsolated);
        Assert.True((await worker.Send(new CheckIsolation())).IsReady);
    }
}
