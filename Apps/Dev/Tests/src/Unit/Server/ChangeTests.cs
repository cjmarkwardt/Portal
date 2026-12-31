namespace Markwardt.Portal.Dev.Tests;

public sealed class ChangeTests
{
    [Fact]
    public async Task AReportOpensAChangeWithItsTextAsTheFirstPrompt()
    {
        await using Rig rig = await Rig.Create();

        string id = await rig.Report(text: "The button does nothing\nSince yesterday.");

        ChangeView change = await rig.Change(id, "developer");
        Assert.Equal(ChangeState.Open, change.Summary.State);
        Assert.Equal("The button does nothing\nSince yesterday.", Assert.Single(change.Prepared).Text);
        Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Title);
    }

    [Fact]
    public async Task AChangeGoesFromPromptToMerged()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        RigJob work = rig.Job(id);
        Assert.Equal(ChangeState.Working, (await rig.Change(id)).Summary.State);
        Assert.Contains("git", work.Instructions, StringComparison.OrdinalIgnoreCase);
        await rig.Complete(id, summary: "Fixed the button.");
        ChangeView ready = await rig.Change(id);
        Assert.Equal(ChangeState.Ready, ready.Summary.State);
        Assert.Contains(ready.Thread, entry => entry.Text == "Fixed the button.");

        await rig.Send("developer", new SetComplete { ChangeId = id, Complete = true });
        Assert.Equal(ChangeState.Complete, (await rig.Change(id)).Summary.State);
        await rig.Send("developer", new MergeChange { ChangeId = id });
        Assert.Equal(ChangeState.Merging, (await rig.Change(id)).Summary.State);
        await rig.Complete(id, JobKind.Merge);

        Assert.Equal(ChangeState.Merged, (await rig.Change(id)).Summary.State);
    }

    [Theory]
    [InlineData(PauseMode.Soft, false)]
    [InlineData(PauseMode.Hard, true)]
    public async Task PausedWorkResumesWhereItStopped(PauseMode mode, bool hard)
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        RigJob first = rig.Job(id);
        rig.Worker.Emit(first.JobId, WorkerEventKind.Started);
        await rig.Pump();

        await rig.Send("developer", new PauseWork { ChangeId = id, Mode = mode });
        Assert.Equal(hard, Assert.Single(rig.Runner.Pauses).Hard);
        rig.Worker.Emit(first.JobId, WorkerEventKind.Paused);
        await rig.Pump();
        Assert.Equal(ChangeState.Paused, (await rig.Change(id)).Summary.State);
        await rig.Send("developer", new ResumeWork { ChangeId = id });

        Assert.Equal(ChangeState.Working, (await rig.Change(id)).Summary.State);
        Assert.True(rig.Job(id).Continue);
    }

    [Fact]
    public async Task DroppingPausedWorkWithNothingQueuedLeavesTheChangeReady()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        string job = rig.Job(id).JobId;
        rig.Worker.Emit(job, WorkerEventKind.Started);
        await rig.Pump();
        await rig.Send("developer", new PauseWork { ChangeId = id, Mode = PauseMode.Hard });
        rig.Worker.Emit(job, WorkerEventKind.Paused);
        await rig.Pump();

        await rig.Send("developer", new DropWork { ChangeId = id });

        Assert.Equal(ChangeState.Ready, (await rig.Change(id)).Summary.State);
    }

    [Fact]
    public async Task ASentPromptJoinsTheWorkAndAQueuedOneFollowsIt()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "First." });
        RigJob first = rig.Job(id);
        rig.Worker.Emit(first.JobId, WorkerEventKind.Started);
        await rig.Pump();

        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Also this." });
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Then this.", Queue = true });
        Assert.Equal(Rig.Framed("Also this."), Assert.Single(rig.Runner.Sent).Prompt);
        Assert.Equal("Then this.", Assert.Single((await rig.Change(id)).Queued).Text);
        await rig.Complete(id);

        Assert.Equal(Rig.Framed("Then this."), rig.Job(id).Prompt);
        Assert.Equal(ChangeState.Working, (await rig.Change(id)).Summary.State);
    }

    [Fact]
    public async Task FailedWorkPausesTheChangeWithWhy()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        string job = rig.Job(id).JobId;

        rig.Worker.Emit(job, WorkerEventKind.Started);
        rig.Worker.Emit(job, WorkerEventKind.Failed, item => item with { Text = "The engine broke." });
        await rig.Pump();

        ChangeView change = await rig.Change(id);
        Assert.Equal(ChangeState.Paused, change.Summary.State);
        Assert.Contains("The engine broke.", change.Pause!.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkAtAUsageLimitResumesByItselfOnceThereIsRoom()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        string job = rig.Job(id).JobId;
        rig.Worker.Emit(job, WorkerEventKind.Started);
        rig.Worker.Emit(job, WorkerEventKind.LimitReached, item => item with { ResetsAt = rig.Time.GetUtcNow().AddHours(1) });
        await rig.Pump();
        await rig.Tick();
        Assert.Equal(ChangeState.Paused, (await rig.Change(id)).Summary.State);

        rig.Time.Pass(TimeSpan.FromMinutes(61));
        await rig.Tick();

        Assert.Equal(ChangeState.Working, (await rig.Change(id)).Summary.State);
        Assert.NotEqual(job, rig.Job(id).JobId);
    }

    [Fact]
    public async Task AutoCompleteAndAutoMergeTakeFinishedWorkIntoItsLine()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SetMode { ChangeId = id, Mode = ChangeMode.Act });
        await rig.Send("developer", new SetAuto { ChangeId = id, AutoComplete = true, AutoMerge = true });
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });

        await rig.Complete(id);
        Assert.Equal(ChangeState.Merging, (await rig.Change(id)).Summary.State);
        await rig.Complete(id, JobKind.Merge);

        Assert.Equal(ChangeState.Merged, (await rig.Change(id)).Summary.State);
    }

    [Fact]
    public async Task ALineMergesOneChangeAtATime()
    {
        await using Rig rig = await Rig.Create();
        List<string> ids = [await rig.Report(), await rig.Report()];
        foreach (string id in ids)
        {
            await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
            await rig.Complete(id);
            await rig.Send("developer", new SetComplete { ChangeId = id, Complete = true });
            await rig.Send("developer", new MergeChange { ChangeId = id });
            rig.Time.Pass(TimeSpan.FromSeconds(1));
        }

        Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Merge);
        await rig.Complete(ids[0], JobKind.Merge);

        Assert.Equal(ids[1], rig.Runner.Jobs.Last(job => job.Kind == JobKind.Merge).ChangeId);
    }

    [Fact]
    public async Task ACycleStartsNewChangesFromItsPromptTimeAfterTime()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("developer", new SaveCycle
        {
            Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 60, MaxRuns = 2 },
        });

        await rig.Tick();
        await rig.Tick();
        RigJob first = Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
        Assert.Equal(Rig.Framed("Tidy up."), first.Prompt);
        await rig.Complete(first.ChangeId);
        rig.Time.Pass(TimeSpan.FromMinutes(61));
        await rig.Tick();
        await rig.Complete(rig.Runner.Jobs.Last(job => job.Kind == JobKind.Work).ChangeId);
        rig.Time.Pass(TimeSpan.FromMinutes(61));
        await rig.Tick();

        Assert.Equal(2, rig.Runner.Jobs.Count(job => job.Kind == JobKind.Work));
    }

    [Fact]
    public async Task APausedCycleStartsNothingUntilResumedAndStaysItsMakers()
    {
        await using Rig rig = await Rig.Create();
        CycleInfo info = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 60 };
        info = info with { Id = (await rig.Send("developer", new SaveCycle { Cycle = info })).Id };
        PauseCycle pause = new() { ProductId = rig.ProductId, CycleId = info.Id, IsPaused = true };

        await rig.Send("owner", pause);
        await rig.Send("developer", new SaveCycle { Cycle = info with { Text = "Tidy more." } });
        await rig.Tick();
        Assert.Empty(rig.Runner.Jobs);

        await rig.Send("owner", pause with { IsPaused = false });
        await rig.Tick();
        RigJob job = Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
        Assert.Equal("developer", Assert.Single((await rig.Change(job.ChangeId)).Credits).Id);
    }

    [Fact]
    public async Task ACancelledChangeCanNameTheOneItDuplicatesUntilItIsReopened()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await rig.Report();
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new CancelChange { ChangeId = second, DuplicateOfId = second }));

        await rig.Send("developer", new CancelChange { ChangeId = second, DuplicateOfId = first });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new CancelChange { ChangeId = first, DuplicateOfId = second }));

        Assert.Equal(first, (await rig.Change(second)).DuplicateOf!.ChangeId);
        await rig.Send("developer", new ReopenChange { ChangeId = second });
        Assert.Null((await rig.Change(second)).DuplicateOf);
    }

    [Fact]
    public async Task APromptIsReleasedWhenItsEditorStopsRenewing()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        string prompt = (await rig.Change(id, "developer")).Prepared[0].Id;
        await rig.Send("developer", new SharePrompt { ChangeId = id, PromptId = prompt, Shared = true });
        await rig.Send("developer", new LockPrompt { ChangeId = id, PromptId = prompt });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SendPrompt { ChangeId = id, PromptId = prompt }));

        rig.Time.Pass(TimeSpan.FromSeconds(61));
        await rig.Tick();

        Assert.Null((await rig.Change(id)).Prepared[0].LockedBy);
    }

    [Fact]
    public async Task WorkItsRunnerLostWaitsAndGoesOnByItself()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        RigJob first = rig.Job(id);
        rig.Time.Pass(TimeSpan.FromMinutes(2));

        // The runner comes back having forgotten what it took.
        await rig.Get<IRunnerService>().Poll(rig.Runner.Id, Rig.AppUrl, new() { Version = "1", IsIsolationReady = true, Engines = -1 });
        ChangeView lost = await rig.Change(id);
        await rig.Tick();
        await rig.Tick();

        RigJob again = rig.Job(id);
        Assert.Contains(lost.Thread.Select(entry => entry.Text).Append(lost.Pause?.Reason ?? ""), text => text.Contains("The runner stopped before the work ended.", StringComparison.Ordinal));
        Assert.NotEqual(first.JobId, again.JobId);
        Assert.Equal(ChangeState.Working, (await rig.Change(id)).Summary.State);
    }
}
