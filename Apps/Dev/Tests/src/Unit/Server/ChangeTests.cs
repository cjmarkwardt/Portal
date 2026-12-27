namespace Markwardt.Portal.Dev.Tests;

public sealed class ChangeTests
{
    [Fact]
    public async Task AReportOpensAChangeWithItsTextAsTheFirstPrompt()
    {
        await using Rig rig = await Rig.Create();

        string id = await rig.Report(text: "The button does nothing\nSince yesterday.");

        ChangeView change = await rig.Change(id);
        Assert.Equal(ChangeState.Open, change.Summary.State);
        Assert.Equal("The button does nothing\nSince yesterday.", Assert.Single(change.Prepared).Text);
        Assert.Single(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Title);
    }

    [Fact]
    public async Task AChangeGoesFromPromptToMerged()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        StartJob work = rig.Job(id);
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
        StartJob first = rig.Job(id);
        rig.Worker.Emit(first.JobId, WorkerEventKind.Started);
        await rig.Pump();

        await rig.Send("developer", new PauseWork { ChangeId = id, Mode = mode });
        Assert.Equal(hard, Assert.Single(rig.Worker.Of<PauseJob>()).Hard);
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
        StartJob first = rig.Job(id);
        rig.Worker.Emit(first.JobId, WorkerEventKind.Started);
        await rig.Pump();

        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Also this." });
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Then this.", Queue = true });
        Assert.Equal("Also this.", Assert.Single(rig.Worker.Of<SendToJob>()).Text);
        Assert.Equal("Then this.", Assert.Single((await rig.Change(id)).Queued).Text);
        await rig.Complete(id);

        Assert.Equal("Then this.", rig.Job(id).Prompt);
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

        Assert.Single(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Merge);
        await rig.Complete(ids[0], JobKind.Merge);

        Assert.Equal(ids[1], rig.Worker.Of<StartJob>().Last(job => job.Kind == JobKind.Merge).ChangeId);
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
        StartJob first = Assert.Single(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);
        Assert.Equal("Tidy up.", first.Prompt);
        await rig.Complete(first.ChangeId);
        rig.Time.Pass(TimeSpan.FromMinutes(61));
        await rig.Tick();
        await rig.Complete(rig.Worker.Of<StartJob>().Last(job => job.Kind == JobKind.Work).ChangeId);
        rig.Time.Pass(TimeSpan.FromMinutes(61));
        await rig.Tick();

        Assert.Equal(2, rig.Worker.Of<StartJob>().Count(job => job.Kind == JobKind.Work));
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
        Assert.Empty(rig.Worker.Of<StartJob>());

        await rig.Send("owner", pause with { IsPaused = false });
        await rig.Tick();
        StartJob job = Assert.Single(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);
        Assert.Equal("developer", Assert.Single((await rig.Change(job.ChangeId)).Credits).Id);
    }

    [Fact]
    public async Task ResumingACycleThatMergesByItselfTakesMayingMerge()
    {
        await using Rig rig = await Rig.Create();
        CycleInfo info = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 60, AutoMerge = true };
        string id = (await rig.Send("developer", new SaveCycle { Cycle = info })).Id;
        await rig.Send("owner", new SetCell { SuiteId = rig.SuiteId, RoleId = await rig.Role("Developer"), Key = PermissionKeys.Merge, State = CellState.Disabled });
        PauseCycle pause = new() { ProductId = rig.ProductId, CycleId = id, IsPaused = true };

        await rig.Send("developer", pause);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", pause with { IsPaused = false }));
        await rig.Send("owner", pause with { IsPaused = false });
    }

    [Fact]
    public async Task EditingACycleWithoutMayingMergeTurnsAutoMergeOffAndCannotTurnItOn()
    {
        await using Rig rig = await Rig.Create();
        CycleInfo info = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 60, AutoMerge = true };
        info = info with { Id = (await rig.Send("developer", new SaveCycle { Cycle = info })).Id };
        await rig.Send("owner", new SetCell { SuiteId = rig.SuiteId, RoleId = await rig.Role("Developer"), Key = PermissionKeys.Merge, State = CellState.Disabled });

        await rig.Send("developer", new SaveCycle { Cycle = info with { Text = "Tidy more." } });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SaveCycle { Cycle = info }));

        CycleInfo kept = Assert.Single((await rig.Send("developer", new GetProduct { ProductId = rig.ProductId })).Cycles);
        Assert.Equal(("Tidy more.", false, true), (kept.Text, kept.AutoMerge, kept.AutoComplete));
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
        string prompt = (await rig.Change(id)).Prepared[0].Id;
        await rig.Send("developer", new LockPrompt { ChangeId = id, PromptId = prompt });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SendPrompt { ChangeId = id, PromptId = prompt }));

        rig.Time.Pass(TimeSpan.FromSeconds(61));
        await rig.Tick();

        Assert.Null((await rig.Change(id)).Prepared[0].LockedBy);
    }

    [Fact]
    public async Task WorkTheWorkerLostStartsAgain()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = id, Text = "Fix it." });
        StartJob first = rig.Job(id);
        rig.Worker.Emit(first.JobId, WorkerEventKind.Started);
        await rig.Pump();

        await rig.Get<IEventProcessor>().Reconcile();
        await rig.Pump();

        StartJob again = rig.Job(id);
        Assert.Equal(first.JobId, again.JobId);
        Assert.True(again.Continue);
    }
}
