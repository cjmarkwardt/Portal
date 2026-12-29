namespace Markwardt.Portal.Dev.Tests;

public sealed class WorkTests
{
    private static async Task<(string Change, StartJob Job)> Working(Rig rig, string prompt = "Fix it.")
    {
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = prompt });
        StartJob job = rig.Job(change);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Started);
        await rig.Pump();
        return (change, job);
    }

    [Fact]
    public async Task AStatusThatTurnsOutToBeTheSummaryIsShownOnce()
    {
        await using Rig rig = await Rig.Create();
        (string change, StartJob job) = await Working(rig);
        foreach (string said in (string[])["Looking.", "Done it.\nCHANGE-TITLE: Fix it"])
        {
            rig.Worker.Emit(job.JobId, WorkerEventKind.Status, item => item with { Text = said });
        }

        await rig.Pump();
        await rig.Complete(change, summary: "Done it.\nCHANGE-TITLE: Fix it");

        ChangeView view = await rig.Change(change);
        Assert.Equal(
            [(ThreadEntryKind.Prompt, "Fix it."), (ThreadEntryKind.Status, "Looking."), (ThreadEntryKind.Summary, "Done it.")],
            view.Thread.Select(entry => (entry.Kind, entry.Text)));
    }

    [Fact]
    public async Task WorkPausedBeforeTheAiHadItsPromptRunsItAgainWithWhatJoinedIt()
    {
        await using Rig rig = await Rig.Create();
        (string change, StartJob job) = await Working(rig);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Also this." });
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Hard });
        rig.Worker.Emit(job.JobId, WorkerEventKind.Paused, item => item with { IsUnprompted = true });
        await rig.Pump();

        await rig.Send("developer", new ResumeWork { ChangeId = change });

        Assert.Equal("Fix it.", rig.Job(change).Prompt);
        Assert.False(rig.Job(change).Continue);
        ChangeView view = await rig.Change(change);
        Assert.Equal("Also this.", Assert.Single(view.Queued).Text);
        Assert.Single(view.Thread, entry => entry.Kind == ThreadEntryKind.Prompt);
    }

    [Fact]
    public async Task AWorkerSlowWithOneThingHoldsUpNeitherRequestsNorAPause()
    {
        await using Rig rig = await Rig.Create();
        (string change, StartJob _) = await Working(rig);
        string other = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = other, Text = "Fix that too." });
        TaskCompletionSource held = new();
        rig.Worker.Held[typeof(SendToJob)] = held.Task;
        TimeSpan soon = TimeSpan.FromSeconds(10);

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Also this." }).WaitAsync(soon);
        await rig.Send("developer", new PauseWork { ChangeId = other, Mode = PauseMode.Hard }).WaitAsync(soon);

        Assert.Equal(rig.Job(other).JobId, Assert.Single(rig.Worker.Of<PauseJob>()).JobId);
        Assert.Equal(ChangeState.Working, (await rig.Change(change).WaitAsync(soon)).Summary.State);
        held.SetResult();
    }

    [Fact]
    public async Task APromptTheEndedWorkNoLongerTakesRunsNext()
    {
        await using Rig rig = await Rig.Create();
        (string change, StartJob job) = await Working(rig);
        rig.Worker.Answers[typeof(SendToJob)] = _ => throw new DevException("The work has ended.");

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Also this." });
        await rig.Complete(change);

        Assert.Equal("Also this.", rig.Job(change).Prompt);
        Assert.NotEqual(job.JobId, rig.Job(change).JobId);
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task ASoftPauseHoldsALoopBeforeItsNextRun()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new StartLoop { ChangeId = change, Text = "Again.", MaxRuns = 3 });

        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Soft });
        await rig.Complete(change);

        Assert.Equal(ChangeState.Paused, (await rig.Change(change)).Summary.State);
        await rig.Send("developer", new ResumeWork { ChangeId = change });
        await rig.Tick();
        Assert.Equal(2, (await rig.Change(change)).Loop!.Runs);
    }

    [Fact]
    public async Task ASwitchOfEffortAppliesToAPromptThatIsRetried()
    {
        await using Rig rig = await Rig.Create();
        (string change, StartJob job) = await Working(rig);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Failed, item => item with { Text = "Not signed in.", IsUnprompted = true });
        await rig.Pump();

        await rig.Send("developer", new SwitchSettings { ChangeId = change, Effort = "high" });
        await rig.Send("developer", new ResumeWork { ChangeId = change });

        Assert.Equal("high", rig.Job(change).Engine.Effort);
    }

    [Fact]
    public async Task AChangeIsNotMergedWhileItMovesAndMergesByItselfOnceMoved()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("owner", new SaveEngine { SuiteId = rig.SuiteId, Engine = new() { Id = "", Name = "Other", Provider = ProviderKind.Claude } })).Id;
        (string change, _) = await Working(rig);
        await rig.Complete(change);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Send("developer", new MoveEngine { ChangeId = change, EngineId = other });

        await rig.Send("developer", new SetAuto { ChangeId = change, AutoComplete = false, AutoMerge = true });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new MergeChange { ChangeId = change }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = other }));
        await rig.Complete(change, JobKind.Summary);

        Assert.Equal(ChangeState.Merging, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task ACancelledMoveLeavesTheChangeOnTheEngineItHad()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("owner", new SaveEngine { SuiteId = rig.SuiteId, Engine = new() { Id = "", Name = "Other", Provider = ProviderKind.Claude } })).Id;
        (string change, _) = await Working(rig);
        await rig.Complete(change);
        string had = (await rig.Change(change)).EngineId!;
        await rig.Send("developer", new MoveEngine { ChangeId = change, EngineId = other });

        await rig.Send("developer", new CancelMove { ChangeId = change });

        ChangeView view = await rig.Change(change);
        Assert.Equal((false, had, ChangeState.Ready), (view.IsMoving, view.EngineId, view.Summary.State));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new CancelMove { ChangeId = change }));
    }

    [Fact]
    public async Task APromptOfAChangeWhoseEngineWasRemovedWaitsForAnother()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("owner", new SaveEngine { SuiteId = rig.SuiteId, Engine = new() { Id = "", Name = "Other", Provider = ProviderKind.Claude } })).Id;
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, EngineId = other, Text = "Fix it." });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = other }));
        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Failed, item => item with { Text = "Broke.", IsUnprompted = true });
        await rig.Pump();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Then this.", Queue = true });
        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = other });

        await rig.Send("developer", new DropWork { ChangeId = change });

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Paused, view.Summary.State);
        Assert.Single(view.Queued);
    }

    [Fact]
    public async Task DroppingWorkPausedBeforeItBeganAbandonsItsPrompt()
    {
        await using Rig rig = await Rig.Create();
        (string change, StartJob job) = await Working(rig);
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Soft });
        rig.Worker.Emit(job.JobId, WorkerEventKind.Paused, item => item with { IsUnprompted = true });
        await rig.Pump();

        await rig.Send("developer", new DropWork { ChangeId = change });

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Ready, view.Summary.State);
        Assert.Empty(view.Queued);
    }

    [Fact]
    public async Task ModelAndEffortComeFromThePromptElseTheEnginesDefaultsAsItAllows()
    {
        await using Rig rig = await Rig.Create();
        EngineInfo engine = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0];
        rig.Worker.Answers[typeof(ListProviderModels)] = _ => new ModelList { Models = [new() { Name = "big", Efforts = ["low", "high"] }, new() { Name = "small", Efforts = ["low"] }] };
        await rig.Send("owner", new SaveEngine
        {
            SuiteId = rig.SuiteId,
            Engine = engine with { Models = [new() { Name = "small", Efforts = ["low"] }, new() { Name = "big", Efforts = ["low", "high"] }], DefaultModel = "big", DefaultEffort = "high" },
        });

        (_, StartJob usual) = await Working(rig);
        string other = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = other, Text = "Fix it.", Model = "small" });

        Assert.Equal(("big", "high"), (usual.Engine.Model, usual.Engine.Effort));
        Assert.Equal(("small", "low"), (rig.Job(other).Engine.Model, rig.Job(other).Engine.Effort));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SendPrompt { ChangeId = other, Text = "More.", Model = "unknown" }));
    }

    [Fact]
    public async Task CancellingALoopAndACycleWhoseMakerLostThePermissionStops()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new StartLoop { ChangeId = change, Text = "Again.", IntervalMinutes = 10 });
        await rig.Send("developer", new CancelLoop { ChangeId = change });
        await rig.Complete(change);
        rig.Time.Pass(TimeSpan.FromMinutes(11));
        await rig.Tick();
        Assert.Single(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);

        await rig.Send("developer", new SaveCycle { Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy." } });
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Reporter });
        await rig.Tick();

        CycleInfo cycle = Assert.Single((await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Cycles);
        Assert.NotNull(cycle.Problem);
        await rig.Send("owner", new RemoveCycle { ProductId = rig.ProductId, CycleId = cycle.Id });
        Assert.Single(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);
    }
}
