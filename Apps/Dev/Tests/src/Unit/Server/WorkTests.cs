namespace Markwardt.Portal.Dev.Tests;

public sealed class WorkTests
{
    private static async Task<(string Change, RigJob Job)> Working(Rig rig, string prompt = "Fix it.")
    {
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = prompt });
        RigJob job = rig.Job(change);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Started);
        await rig.Pump();
        return (change, job);
    }

    [Fact]
    public async Task AStatusThatTurnsOutToBeTheSummaryIsShownOnce()
    {
        await using Rig rig = await Rig.Create();
        (string change, RigJob job) = await Working(rig);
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
        (string change, RigJob job) = await Working(rig);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Also this." });
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Hard });
        rig.Worker.Emit(job.JobId, WorkerEventKind.Paused, item => item with { IsUnprompted = true });
        await rig.Pump();

        await rig.Send("developer", new ResumeWork { ChangeId = change });

        Assert.Equal(Rig.Framed("Fix it."), rig.Job(change).Prompt);
        Assert.False(rig.Job(change).Continue);
        ChangeView view = await rig.Change(change);
        Assert.Equal("Also this.", Assert.Single(view.Queued).Text);
        Assert.Single(view.Thread, entry => entry.Kind == ThreadEntryKind.Prompt);
    }

    [Fact]
    public async Task ARunnerSlowToTakeThingsHoldsUpNeitherRequestsNorAPause()
    {
        await using Rig rig = await Rig.Create();
        (string change, RigJob _) = await Working(rig);
        string other = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = other, Text = "Fix that too." });
        rig.Runner.IsHolding = true;
        TimeSpan soon = TimeSpan.FromSeconds(10);

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Also this." }).WaitAsync(soon);
        await rig.Send("developer", new PauseWork { ChangeId = other, Mode = PauseMode.Hard }).WaitAsync(soon);

        Assert.Equal(ChangeState.Working, (await rig.Change(change).WaitAsync(soon)).Summary.State);
        Assert.Empty(rig.Runner.Pauses);
        rig.Runner.IsHolding = false;
        await rig.Pump();
        Assert.Equal((rig.Job(other).JobId, true), Assert.Single(rig.Runner.Pauses));
        Assert.Equal(Rig.Framed("Also this."), Assert.Single(rig.Runner.Sent).Prompt);
    }

    [Fact]
    public async Task APromptTheEndedWorkNoLongerTakesRunsNext()
    {
        await using Rig rig = await Rig.Create();
        (string change, RigJob job) = await Working(rig);
        rig.Runner.IsRefusing = true;

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Also this." });
        await rig.Complete(change);

        Assert.Equal(Rig.Framed("Also this."), rig.Job(change).Prompt);
        Assert.NotEqual(job.JobId, rig.Job(change).JobId);
        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Working, view.Summary.State);
        Assert.Equal(["Fix it.", "Also this."], view.Thread.Where(entry => entry.Kind == ThreadEntryKind.Prompt).Select(entry => entry.Text));
    }

    [Fact]
    public async Task APromptTheWorkTookIsNotRunAgain()
    {
        await using Rig rig = await Rig.Create();
        (string change, RigJob job) = await Working(rig);

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Also this." });
        await rig.Complete(change);

        Assert.Equal(job.JobId, rig.Job(change).JobId);
        ChangeView view = await rig.Change(change);
        Assert.Equal((ChangeState.Ready, 0), (view.Summary.State, view.Queued.Count));
    }

    [Fact]
    public async Task ARunnerThatDoesNotSayWhatWasTakenHasNothingRunAgain()
    {
        await using Rig rig = await Rig.Create();
        (string change, RigJob job) = await Working(rig);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Also this." });

        await rig.Get<IRunnerService>().Finish(rig.Runner.Id, new() { JobId = job.JobId, Success = true, Summary = "Done." });

        Assert.Equal(job.JobId, rig.Job(change).JobId);
        Assert.Equal(ChangeState.Ready, (await rig.Change(change)).Summary.State);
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
    public async Task ASwitchOfLevelAppliesToAPromptThatIsRetried()
    {
        await using Rig rig = await Rig.Create();
        AgentPick agent = await rig.AddAgent("Two", "owner", [rig.Level([[rig.EngineId]], "Quick", "low"), rig.Level([[rig.EngineId]], "Careful", "high")]);
        string careful = (await rig.Send("owner", new GetAgents())).Agents.Single(item => item.Agent.Id == agent.AgentId).Agent.Levels[1].Id;
        (string change, RigJob job) = await Working(rig);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Failed, item => item with { Text = "Not signed in.", IsUnprompted = true });
        await rig.Pump();

        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = agent with { LevelId = careful } });
        await rig.Send("developer", new ResumeWork { ChangeId = change });

        Assert.Equal("high", rig.Job(change).Engine.Effort);
    }

    [Fact]
    public async Task APromptOfAChangeWhoseEngineWasRemovedWaitsForAnother()
    {
        await using Rig rig = await Rig.Create();
        string other = await rig.AddEngine("Other");
        AgentPick agent = await rig.AddAgent("Other", "owner", [[other]]);
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = agent });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Failed, item => item with { Text = "Broke.", IsUnprompted = true });
        await rig.Pump();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Then this.", Queue = true });
        await rig.Send("owner", new RemoveEngine { EngineId = other });

        await rig.Send("developer", new DropWork { ChangeId = change });

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Paused, view.Summary.State);
        Assert.Single(view.Queued);
    }

    [Fact]
    public async Task DroppingWorkPausedBeforeItBeganAbandonsItsPrompt()
    {
        await using Rig rig = await Rig.Create();
        (string change, RigJob job) = await Working(rig);
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Soft });
        rig.Worker.Emit(job.JobId, WorkerEventKind.Paused, item => item with { IsUnprompted = true });
        await rig.Pump();

        await rig.Send("developer", new DropWork { ChangeId = change });

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Ready, view.Summary.State);
        Assert.Empty(view.Queued);
    }

    [Fact]
    public async Task ModelAndEffortAreThoseOfTheLevel()
    {
        await using Rig rig = await Rig.Create();
        AgentLevel level = new() { Id = Ids.New(), Name = "Big", Groups = [[new() { EngineId = rig.EngineId, Model = "opus", Effort = "high" }]] };
        AgentPick big = await rig.AddAgent("Big", "owner", [level]);

        (_, RigJob usual) = await Working(rig);
        string other = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = other, Pick = big });
        await rig.Send("developer", new SendPrompt { ChangeId = other, Text = "Fix it." });

        Assert.Equal(("sonnet", "medium"), (usual.Engine.Model, usual.Engine.Effort));
        Assert.Equal(("opus", "high"), (rig.Job(other).Engine.Model, rig.Job(other).Engine.Effort));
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
        Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Work);

        await rig.Send("developer", new SaveCycle { Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy." } });
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Reporter });
        await rig.Tick();

        CycleInfo cycle = Assert.Single((await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Cycles);
        Assert.NotNull(cycle.Problem);
        await rig.Send("owner", new RemoveCycle { ProductId = rig.ProductId, CycleId = cycle.Id });
        Assert.Single(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
    }
}
