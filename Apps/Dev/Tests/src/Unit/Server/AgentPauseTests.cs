namespace Markwardt.Portal.Dev.Tests;

/// <summary>Agents paused by their owner: their work stops at once, what comes meanwhile waits, and all of it goes on afterwards.</summary>
public sealed class AgentPauseTests
{
    private static Task Pause(Rig rig, bool isPaused = true, string? agent = null, string user = "owner", string? suite = null)
        => rig.Send(user, new PauseAgent { SuiteId = suite, AgentId = agent ?? rig.AgentId, IsPaused = isPaused });

    private static async Task Resume(Rig rig, string? agent = null)
    {
        await Pause(rig, false, agent);
        await rig.Tick();
    }

    private static async Task<string> Working(Rig rig, string text = "Fix it.", string? agent = null)
    {
        string change = await rig.Report();
        if (agent is not null)
        {
            await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
        }

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = text });
        return change;
    }

    private static async Task Stopped(Rig rig, RigJob job)
    {
        rig.Worker.Emit(job.JobId, WorkerEventKind.Started);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Paused, item => item with { Commit = "half", HasChanges = true });
        await rig.Pump();
    }

    private static int Jobs(Rig rig, JobKind kind)
        => rig.Runner.Jobs.Count(job => job.Kind == kind);

    private static Task<string> SuiteAgent(Rig rig)
        => rig.Send("owner", new SaveAgent { SuiteId = rig.SuiteId, Agent = new() { Id = "", Name = "Team", Groups = [[new() { AgentId = rig.AgentId }]] } }).ContinueWith(saved => saved.Result.Id, TaskScheduler.Default);

    [Fact]
    public async Task WorkUnderWayStopsAtOnceAndContinuesOnceTheAgentIsResumed()
    {
        await using Rig rig = await Rig.Create();
        string change = await Working(rig);
        RigJob first = rig.Job(change);

        await Pause(rig);

        Assert.Equal((first.JobId, true), Assert.Single(rig.Runner.Pauses));
        await Stopped(rig, first);
        await rig.Tick();
        ChangeView waiting = await rig.Change(change);
        Assert.Equal((ChangeState.Paused, "Waiting: its agent is paused.", true), (waiting.Summary.State, waiting.Pause!.Reason, waiting.Pause.AutoResumes));
        Assert.True(waiting.Agent!.Usage.IsPaused);
        Assert.Equal(1, Jobs(rig, JobKind.Work));

        await Resume(rig);

        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
        Assert.Equal(2, Jobs(rig, JobKind.Work));
        Assert.True(rig.Job(change).Continue);
        Assert.False((await rig.Change(change)).Agent!.Usage.IsPaused);
    }

    [Fact]
    public async Task NewPromptsAreQueuedAndStartOnceTheAgentIsResumed()
    {
        await using Rig rig = await Rig.Create();
        await Pause(rig);

        string change = await Working(rig);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "And that." });
        await rig.Tick();

        Assert.Equal(0, Jobs(rig, JobKind.Work));
        Assert.Equal(["Fix it.", "And that."], (await rig.Change(change)).Queued.Select(prompt => prompt.Text));
        Assert.Equal("Waiting: its agent is paused.", (await rig.Change(change)).Pause!.Reason);

        await Resume(rig);

        Assert.Contains("> Fix it.", rig.Job(change).Prompt, StringComparison.Ordinal);
        await rig.Complete(change);
        Assert.Contains("> And that.", rig.Job(change).Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkNoRunnerHasYetGoesBackToTheQueue()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.IsHolding = true;
        string change = await Working(rig);

        await Pause(rig);
        rig.Runner.IsHolding = false;
        await rig.Tick();

        Assert.Equal(0, Jobs(rig, JobKind.Work));
        Assert.Equal("Fix it.", Assert.Single((await rig.Change(change)).Queued).Text);
        await Resume(rig);
        Assert.Contains("> Fix it.", rig.Job(change).Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkOfARunnerThatIsOffIsStoppedWithoutIt()
    {
        await using Rig rig = await Rig.Create();
        string change = await Working(rig);
        rig.Runner.IsAway = true;
        rig.Time.Pass(TimeSpan.FromMinutes(5));

        await Pause(rig);

        Assert.Equal("Waiting: its agent is paused.", (await rig.Change(change)).Pause!.Reason);
        rig.Runner.IsAway = false;
        await rig.Tick();
        Assert.Equal(1, Jobs(rig, JobKind.Work));
        await Resume(rig);
        Assert.Equal(2, Jobs(rig, JobKind.Work));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WorkAPersonPausedStaysPausedWhenTheAgentIsResumed(bool isStopped)
    {
        await using Rig rig = await Rig.Create();
        string change = await Working(rig);
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Soft });
        if (isStopped)
        {
            await Stopped(rig, rig.Job(change));
        }

        await Pause(rig);
        if (!isStopped)
        {
            Assert.True(rig.Runner.Pauses.Last().Hard);
            await Stopped(rig, rig.Job(change));
        }

        await Resume(rig);

        ChangeView view = await rig.Change(change);
        Assert.Equal((ChangeState.Paused, false), (view.Summary.State, view.Pause!.AutoResumes));
        Assert.Equal(1, Jobs(rig, JobKind.Work));
    }

    [Fact]
    public async Task AMergeUnderWayIsTakenUpAgainAndAnotherWaitsInTheQueue()
    {
        await using Rig rig = await Rig.Create();
        string change = await Working(rig);
        await rig.Complete(change);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = change });
        RigJob merge = rig.Job(change, JobKind.Merge);

        await Pause(rig);
        await rig.Tick();

        Assert.Contains(merge.JobId, rig.Runner.Cancels);
        Assert.Equal(ChangeState.Merging, (await rig.Change(change)).Summary.State);
        Assert.Equal(1, Jobs(rig, JobKind.Merge));
        await Resume(rig);
        Assert.Equal(2, Jobs(rig, JobKind.Merge));
        await rig.Complete(change, JobKind.Merge);
        Assert.Equal(ChangeState.Merged, (await rig.Change(change)).Summary.State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnUpdateWaitsWhetherItWasUnderWayOrAskedForMeanwhile(bool isUnderWay)
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)["other"]) };
        string change = await Working(rig);
        await rig.Complete(change);
        await rig.Merged();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)[]) };
        if (!isUnderWay)
        {
            await Pause(rig);
        }

        await rig.Send("developer", new UpdateChange { ChangeId = change });
        await Pause(rig);
        await rig.Tick();

        int before = isUnderWay ? 1 : 0;
        ChangeView waiting = await rig.Change(change);
        Assert.Equal((ChangeState.Ready, true, (string?)null), (waiting.Summary.State, waiting.IsUpdateWaiting, waiting.UpdateFailure));
        Assert.Equal(before, Jobs(rig, JobKind.Update));

        await Resume(rig);

        Assert.Equal(before + 1, Jobs(rig, JobKind.Update));
        Assert.Equal((true, false), ((await rig.Change(change)).Summary.IsUpdating, (await rig.Change(change)).IsUpdateWaiting));
        await rig.Complete(change, JobKind.Update);
        Assert.Equal((ChangeState.Ready, 0), ((await rig.Change(change)).Summary.State, (await rig.Change(change)).Summary.Behind));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASideChatsQuestionWaitsAndIsAnsweredAfterwards(bool isUnderWay)
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        if (!isUnderWay)
        {
            await Pause(rig);
        }

        string chat = (await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "How far?" })).Id;
        await Pause(rig);
        await rig.Tick();

        int before = isUnderWay ? 1 : 0;
        SideChatView waiting = await rig.Send("developer", new GetSideChat { ChatId = chat });
        Assert.Equal((true, "Waiting for an agent", null), (waiting.Summary.IsAnswering, waiting.Summary.Activity, waiting.Problem));
        Assert.Equal(before, Jobs(rig, JobKind.Chat));

        await Resume(rig);
        Assert.Equal(before + 1, Jobs(rig, JobKind.Chat));
        await rig.Complete(change, JobKind.Chat, "Far.");

        SideChatView answered = await rig.Send("developer", new GetSideChat { ChatId = chat });
        Assert.Equal(["How far?", "Far."], answered.Messages.Select(message => message.Text));
        Assert.False(answered.Summary.IsAnswering);
    }

    [Fact]
    public async Task AWaitingQuestionCanBeStopped()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await Pause(rig);
        string chat = (await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "How far?" })).Id;

        await rig.Send("developer", new StopSideChat { ChatId = chat });
        await Resume(rig);

        SideChatView view = await rig.Send("developer", new GetSideChat { ChatId = chat });
        Assert.Equal((false, "Stopped."), (view.Summary.IsAnswering, view.Problem));
        Assert.Equal(0, Jobs(rig, JobKind.Chat));
    }

    [Fact]
    public async Task AMissionWaitsWithItsPicksAndMessages()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Tick();
        RigJob pick = rig.Planned();

        await Pause(rig);
        await rig.Send("developer", new AskPlanner { CycleId = mission, Text = "Only tests." });
        await rig.Tick();

        Assert.Contains(pick.JobId, rig.Runner.Cancels);
        CycleView waiting = await rig.Mission(mission);
        Assert.Equal("Its agent is paused", waiting.Summary.Why);
        Assert.True(waiting.Planner!.IsWaiting);
        Assert.Equal((1, 0), (Jobs(rig, JobKind.Pick), Jobs(rig, JobKind.Chat)));

        await Resume(rig);

        Assert.Equal((1, 1), (Jobs(rig, JobKind.Chat), Jobs(rig, JobKind.Brief)));
    }

    [Theory]
    [InlineData(ReleaseStep.Build, true)]
    [InlineData(ReleaseStep.Deploy, false)]
    public async Task AReleasesScriptIsRunAgainButADeployUnderWayIsLetFinish(ReleaseStep step, bool isCutOff)
    {
        await using Rig rig = await Rig.Create();
        if (step == ReleaseStep.Deploy)
        {
            rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile { Build = "Scripts/Build.cs", Deploy = "Scripts/Deploy.cs" };
            rig.Worker.Answers[typeof(ReadTreeFile)] = request => new FileContent { Path = ((ReadTreeFile)request).Path, Text = "send();" };
        }

        await rig.Merged();
        string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "Notes" })).Id;
        await rig.Tick();
        if (step == ReleaseStep.Deploy)
        {
            await rig.Ran();
            string hash = (await rig.Send("manager", new GetRelease { ReleaseId = release })).Script!.Hash;
            await rig.Send("manager", new ApproveDeploy { ReleaseId = release, Hash = hash });
        }

        RunnerJob script = rig.Runner.Scripts[^1];
        Assert.Equal(step, script.Step);

        await Pause(rig);
        await rig.Tick();

        Assert.Equal(isCutOff, rig.Runner.Cancels.Contains(script.Id));
        int before = rig.Runner.Scripts.Count;
        await Resume(rig);
        Assert.Equal(isCutOff ? before + 1 : before, rig.Runner.Scripts.Count);
    }

    [Fact]
    public async Task PausingAnAgentHoldsThoseThatBorrowItUnlessTheyHaveAnother()
    {
        await using Rig rig = await Rig.Create();
        string engine = await rig.AddEngine("Second");
        string backed = await rig.AddAgent(rig.Named("Backed", [[rig.EngineId]]) with { Groups = [[new() { AgentId = rig.AgentId }], [new() { EngineId = engine }]] }, "owner");
        string alone = await rig.AddAgent(rig.Named("Alone", []) with { Groups = [[new() { AgentId = rig.AgentId }]] }, "owner");
        string moves = await Working(rig, agent: backed);
        string waits = await Working(rig, agent: alone);

        await Pause(rig);
        await Stopped(rig, rig.Job(moves));
        await Stopped(rig, rig.Job(waits));

        Assert.Equal(engine, rig.Job(moves).Engine.EngineId);
        Assert.Equal(ChangeState.Working, (await rig.Change(moves)).Summary.State);
        Assert.Equal("Waiting: its agent is paused.", (await rig.Change(waits)).Pause!.Reason);
    }

    [Fact]
    public async Task WorkAPausedAgentHelpsWithGoesOnWithoutIt()
    {
        await using Rig rig = await Rig.Create();
        string helper = await rig.AddAgent("Reviewer", "owner", [[await rig.AddEngine("Second")]]);
        string agent = await rig.AddAgent(rig.Named("Main", [[rig.EngineId]]) with { Helpers = [new() { AgentId = helper, Purpose = "Reviews" }] }, "owner");
        string change = await Working(rig, agent: agent);
        Assert.Single(rig.Job(change).Handed.Helpers);

        await Pause(rig, agent: helper);
        await Stopped(rig, rig.Job(change));

        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
        Assert.Equal((true, 0), (rig.Job(change).Continue, rig.Job(change).Handed.Helpers.Count));
    }

    [Fact]
    public async Task OnlyItsOwnerPausesAPersonalAgent()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "manager", Role = Role.Host });

        await Assert.ThrowsAsync<DevException>(() => Pause(rig, user: "manager"));
        await Assert.ThrowsAsync<DevException>(() => Pause(rig, user: "manager", suite: rig.SuiteId));
        await Assert.ThrowsAsync<DevException>(() => Pause(rig, user: "developer"));
        Assert.False(Assert.Single((await rig.Send("owner", new GetAgents())).Agents).IsPaused);

        await Pause(rig);
        AgentView own = Assert.Single((await rig.Send("owner", new GetAgents())).Agents);
        Assert.Equal((true, true, false), (own.IsPaused, own.Usage.IsPaused, own.Usage.IsAvailable));
    }

    [Fact]
    public async Task AnyHostPausesASuiteAgentAndNobodyBelow()
    {
        await using Rig rig = await Rig.Create();
        string agent = await SuiteAgent(rig);
        string change = await Working(rig, agent: agent);

        await Assert.ThrowsAsync<DevException>(() => Pause(rig, agent: agent, user: "developer", suite: rig.SuiteId));
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "manager", Role = Role.Host });
        await Pause(rig, agent: agent, user: "manager", suite: rig.SuiteId);
        await Stopped(rig, rig.Job(change));

        Assert.Equal("Waiting: its agent is paused.", (await rig.Change(change)).Pause!.Reason);

        // The personal agent it names goes on for others.
        Assert.Equal(ChangeState.Working, (await rig.Change(await Working(rig))).Summary.State);
        await rig.Send("owner", new PauseAgent { SuiteId = rig.SuiteId, AgentId = agent, IsPaused = false });
        await rig.Tick();
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task EditingAPausedAgentLeavesItPausedAndARestartToo()
    {
        await using Rig rig = await Rig.Create();
        await Pause(rig);

        await rig.Send("owner", new SaveAgent { Agent = rig.Named("Renamed", [[rig.EngineId]]) with { Id = rig.AgentId } });
        await rig.Restart();

        AgentView own = Assert.Single((await rig.Send("owner", new GetAgents())).Agents);
        Assert.Equal(("Renamed", true), (own.Agent.Name, own.IsPaused));
    }
}
