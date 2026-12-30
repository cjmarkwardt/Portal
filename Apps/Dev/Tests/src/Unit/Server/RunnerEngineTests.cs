namespace Markwardt.Portal.Dev.Tests;

/// <summary>Registered runners, the engines on them and the personal agents of those engines in a suite.</summary>
public sealed class RunnerEngineTests
{
    private static async Task<(RunnerRig Runner, string Engine)> Engine(Rig rig, string user = "developer")
    {
        RunnerRig runner = await RunnerRig.Register(rig, user);
        return (runner, await runner.Engine(user));
    }

    private static async Task<(RunnerRig Runner, string Engine, AgentPick Agent)> Added(Rig rig, bool isShared = false, string user = "developer")
    {
        (RunnerRig runner, string engine) = await Engine(rig, user);
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = user, Role = Role.Host });
        return (runner, engine, await rig.AddAgent("Mine", user, [[engine]], isShared));
    }

    private static async Task<string> Working(Rig rig, AgentPick agent, string user = "developer")
    {
        string change = await rig.Report();
        await rig.Send(user, new SetAgent { ChangeId = change, Pick = agent });
        await rig.Send(user, new SendPrompt { ChangeId = change, Text = "Fix it." });
        return change;
    }

    private static async Task<IReadOnlyList<AgentView>> Agents(Rig rig, string user = "owner")
        => [.. (await rig.Send(user, new GetSuiteAgents { SuiteId = rig.SuiteId })).Agents.Where(agent => agent.Agent.Name == "Mine")];

    [Fact]
    public async Task OnlyADeveloperRegistersAndAComputerHasOneRegistrationForEachAccount()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new CreatePairing()));
        RunnerRig first = await RunnerRig.Register(rig, "developer");
        RunnerRig again = await RunnerRig.Register(rig, "developer");
        RunnerRig other = await RunnerRig.Register(rig, "manager");

        Assert.Equal(first.Id, again.Id);
        Assert.NotEqual(first.Id, other.Id);
        Assert.Equal(first.Id, Assert.Single((await rig.Send("developer", new GetRunners())).Runners).Id);
        Assert.Equal(other.Id, Assert.Single((await rig.Send("manager", new GetRunners())).Runners).Id);
    }

    [Fact]
    public async Task AnAddedEngineHasItsRunnerGetTheToolAndNoAgentUsesItYet()
    {
        await using Rig rig = await Rig.Create();

        (RunnerRig runner, string engine) = await Engine(rig);
        await runner.Poll();

        RunnerJob install = Assert.Single(runner.Taken);
        Assert.Equal((RunnerJobKind.Install, "claude", engine), (install.Kind, install.Provider, install.EngineId));
        RunnerEngine shown = Assert.Single(Assert.Single((await rig.Send("developer", new GetRunners())).Runners).Engines);
        Assert.Equal(("Mine", 0), (shown.Engine.Name, shown.Agents.Count));
    }

    [Fact]
    public async Task AKeyGoesToTheRunnerAndIsNotKept()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig runner = await RunnerRig.Register(rig, "developer");
        Task<IdResult> saving = rig.Send("developer", new SaveEngine { RunnerId = runner.Id, Engine = new() { Id = "", Name = "Keyed", Provider = ProviderKind.Claude, ApiKey = "secret-key" } });

        RunnerQuery key = await runner.Answer(query => new() { QueryId = query.Id });
        string id = (await saving).Id;

        Assert.Equal((RunnerQueryKind.Key, "secret-key", id), (key.Kind, key.ApiKey, key.EngineId));
        EngineData kept = rig.Store.Global.Engines.Find(id)!;
        Assert.True(kept.HasKey);
    }

    [Fact]
    public async Task OnlyItsOwnerPutsChangesOnAPersonalAgentUnlessItIsShared()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig _, string _, AgentPick agent) = await Added(rig);
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SetAgent { ChangeId = change, Pick = agent }));
        await rig.Send("developer", new AddSuiteAgent { SuiteId = rig.SuiteId, AgentId = agent.AgentId, IsShared = true });
        await rig.Send("manager", new SetAgent { ChangeId = change, Pick = agent });
        await rig.Send("manager", new SendPrompt { ChangeId = change, Text = "Fix it." });

        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
        AgentView seen = Assert.Single(await Agents(rig, "manager"));
        Assert.Equal((true, false, "developer"), (seen.IsShared, seen.CanShare, seen.Owner!.Name));
    }

    [Fact]
    public async Task AWaitingRunnerIsWokenWhenWorkIsQueuedForIt()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig runner, string engine, AgentPick agent) = await Added(rig);
        await runner.Poll();
        runner.Taken.Clear();

        Task<RunnerJobs> waiting = runner.Poll();
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);
        await Working(rig, agent);
        RunnerJobs woken = await waiting.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(RunnerJobKind.Work, Assert.Single(woken.Jobs).Kind);
        Assert.Equal(engine, woken.Jobs[0].EngineId);
    }

    [Fact]
    public async Task AnOwnerRemovesAnEngineAndItsWorkWaits()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig runner, string engine, AgentPick agent) = await Added(rig);
        string change = await Working(rig, agent);
        await runner.Poll();
        RunnerJob work = runner.Taken.Single(job => job.Kind == RunnerJobKind.Work);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemoveEngine { EngineId = engine }));
        await rig.Send("developer", new RemoveEngine { EngineId = engine });
        await runner.Poll(work.Id);

        Assert.Null(rig.Store.Global.Engines.Find(engine));
        Assert.Contains(runner.Taken, job => job.Kind == RunnerJobKind.Cancel && job.TargetJobId == work.Id);
        Assert.Equal(ChangeState.Paused, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task SomeoneNoLongerAHostTakesTheirAgentsAlongAndKeepsTheirEngines()
    {
        await using Rig rig = await Rig.Create();
        await Added(rig, true);

        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Developer });
        await rig.Tick();

        Assert.Empty(await Agents(rig));
        Assert.Single((await rig.Send("developer", new GetRunners())).Runners.Single().Engines);
        Assert.Single((await rig.Send("developer", new GetAgents())).Agents);
    }

    [Fact]
    public async Task UnregisteringRemovesTheEnginesAndTellsTheRunnerWhenItNextConnects()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig runner, string engine, AgentPick _) = await Added(rig);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new RemoveRunner { RunnerId = runner.Id }));
        await rig.Send("developer", new RemoveRunner { RunnerId = runner.Id });

        Assert.Null(rig.Store.Global.Engines.Find(engine));
        Assert.Empty(Assert.Single(Assert.Single(await Agents(rig)).Usage).Groups);
        Assert.Empty((await rig.Send("developer", new GetRunners())).Runners);
        Assert.True((await runner.Poll()).IsUnregistered);
        Assert.Null(rig.Store.Global.Runners.Find(runner.Id));
    }

    [Fact]
    public async Task ALocalRunIsClaimedOnceWithItsTicket()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile { Actions = [new() { Name = "Play", Script = "Play.cs", IsRemote = false }] };

        RunStarted started = await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Play", LineId = rig.LineId });

        IRunnerService runners = rig.Get<IRunnerService>();
        string principal = (await runners.Authenticate(started.Ticket!))!;
        Assert.Null(await runners.Authenticate(started.Ticket![..^1]));
        await Assert.ThrowsAsync<DevException>(() => runners.Claim(principal, new() { RunId = "other" }));
        RunnerJob job = await runners.Claim(principal, new() { RunId = started.Id });
        await Assert.ThrowsAsync<DevException>(() => runners.Claim(principal, new() { RunId = started.Id }));

        Assert.Equal((RunnerJobKind.Action, "Play.cs"), (job.Kind, job.Script));
        await runners.Finish(principal, new() { JobId = job.Id, Success = true });
        Assert.Equal(RunState.Succeeded, (await rig.Send("developer", new GetRun { RunId = started.Id })).State);
        Assert.Null(await runners.Authenticate(started.Ticket!));
    }
}
