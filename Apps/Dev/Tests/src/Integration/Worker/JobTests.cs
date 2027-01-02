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
        Assert.Equal("major", (await worker.Do("c3", "compat major")).Report!.Line);
    }

    [Fact]
    public async Task AQuestionThatBelongsToNoChangeIsAnsweredInItsShapeWithoutACopy()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();

        EngineAnswer answer = await worker.Send(new AskEngine { Engine = worker.Engine, Prompt = "Write a title.\n\nThe list does not sort\nMore", Instructions = "", Shape = AnswerShape.Of<ChangeDescription>() });

        Assert.Equal("The list does not sort", AnswerShape.Read<ChangeDescription>(answer.Text)!.Title);
        Assert.DoesNotContain(worker.Events, item => item.Kind is WorkerEventKind.Started);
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
        StartJob slow = worker.Work("c1", "status going\nsleep 60");
        StartJob next = worker.Work("c1", "write a.txt a") with { JobId = "after" };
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

        // How a job ended is told just before its place is free.
        for (int attempt = 0; attempt < 100 && (await worker.Send(new GetStatus())).JobIds.Count > 0; attempt++)
        {
            await Task.Delay(50);
        }

        Assert.Empty((await worker.Send(new GetStatus())).JobIds);
        Assert.DoesNotContain(worker.Events, item => item.JobId == slow.JobId && item.Kind is WorkerEventKind.Completed or WorkerEventKind.Failed);
    }

    [Fact]
    public async Task InterruptedWorkGoesOnAfterARestartAndScriptsAreNotRunAgain()
    {
        await using WorkerFixture worker = await WorkerFixture.Start();
        await worker.Do("c0", "write slow.cs System.Threading.Thread.Sleep(60000);");
        await worker.Merge("c0");
        StartJob work = worker.Work("c1", "write one.txt 1\nstatus going\nsleep 3\nwrite two.txt 2");
        await worker.Send(work);
        await worker.Until(item => item.Text == "going");
        await worker.Send(worker.Script("script1", "slow.cs", "System.Threading.Thread.Sleep(60000);"));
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
