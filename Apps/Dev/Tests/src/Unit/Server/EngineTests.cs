namespace Markwardt.Portal.Dev.Tests;

/// <summary>Engines on runners, and what Dev asks and keeps of them.</summary>
public sealed class EngineTests
{
    private static SaveEngine Save(Rig rig, EngineInfo engine)
        => new() { RunnerId = rig.Runner.Id, Engine = engine };

    private static EngineInfo Added(ProviderKind provider = ProviderKind.Claude)
        => new() { Id = "", Name = "Other", Provider = provider };

    private static async Task<EngineInfo> Engine(Rig rig, string name = "Claude")
        => (await rig.Send("owner", new GetRunners())).Runners.Single(runner => runner.Id == rig.Runner.Id).Engines.Single(engine => engine.Engine.Name == name).Engine;

    private static string? Default(SuiteAgentsView view)
        => view.Defaults.FirstOrDefault(item => item.Use == DefaultUse.NewChanges)?.Groups.SelectMany(group => group).SingleOrDefault();

    private static void Used(Rig rig, double percent)
        => rig.Runner.Answers[RunnerQueryKind.Usage] = query => new() { QueryId = query.Id, Usage = [new() { Name = "Session", Percent = percent }] };

    [Fact]
    public async Task ANewSuiteHasNoAgentAndTheFirstOneOpenToAllBecomesTheDefault()
    {
        await using Rig rig = await Rig.Create();
        string suite = (await rig.Send("owner", new CreateSuite { Name = "Next" })).Id;
        SuiteAgentsView empty = await rig.Send("owner", new GetSuiteAgents { SuiteId = suite });

        await rig.Send("owner", new AddSuiteAgent { SuiteId = suite, AgentId = rig.AgentId, IsShared = false });
        SuiteAgentsView unshared = await rig.Send("owner", new GetSuiteAgents { SuiteId = suite });
        await rig.Send("owner", new AddSuiteAgent { SuiteId = suite, AgentId = rig.AgentId, IsShared = true });

        Assert.Equal((0, (string?)null, (string?)null), (empty.Agents.Count, Default(empty), Default(unshared)));
        Assert.Equal(rig.AgentId, Default(await rig.Send("owner", new GetSuiteAgents { SuiteId = suite })));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASuiteStartsWithTheAgentsItIsCreatedWith(bool isShared)
    {
        await using Rig rig = await Rig.Create();

        string suite = (await rig.Send("owner", new CreateSuite { Name = "Next", AgentIds = [rig.AgentId], ShareAgents = isShared })).Id;

        SuiteAgentsView agents = await rig.Send("owner", new GetSuiteAgents { SuiteId = suite });
        Assert.Equal(rig.AgentId, Assert.Single(agents.Agents).Agent.Id);
        Assert.Equal(isShared ? rig.AgentId : null, Default(agents));
    }

    [Fact]
    public async Task ASuiteStartsWithTheDefaultAgentItIsGiven()
    {
        await using Rig rig = await Rig.Create();
        AgentInfo mine = Assert.Single((await rig.Send("owner", new GetAgents())).Agents, agent => agent.Agent.Id == rig.AgentId).Agent;
        string other = (await rig.Send("owner", new SaveAgent { Agent = mine with { Id = string.Empty, Name = "Second" } })).Id;

        string suite = (await rig.Send("owner", new CreateSuite { Name = "Next", AgentIds = [rig.AgentId, other], DefaultAgentId = other })).Id;

        Assert.Equal(other, Default(await rig.Send("owner", new GetSuiteAgents { SuiteId = suite })));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ASuiteIsNotCreatedWithADefaultAgentItWouldNotHaveForAll(bool isAdded, bool isShared)
    {
        await using Rig rig = await Rig.Create();
        CreateSuite request = new() { Name = "Next", AgentIds = isAdded ? [rig.AgentId] : [], ShareAgents = isShared, DefaultAgentId = rig.AgentId };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", request));

        Assert.Single(await rig.Spaces.Items("repositories"));
    }

    [Fact]
    public async Task ASuiteIsNotCreatedWithSomeoneElsesAgent()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new CreateSuite { Name = "Next", AgentIds = [rig.AgentId] }));

        Assert.Single(await rig.Spaces.Items("repositories"));
    }

    [Fact]
    public async Task NoAiWorkStartsWithoutAnAgent()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("owner", new RemoveAgent { SuiteId = rig.SuiteId, AgentId = rig.AgentId });

        string change = await rig.Report();
        DevException sent = await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new AddChange { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Another.", Start = true }));

        Assert.Equal("Add an agent to the suite to start AI work.", sent.Message);
        Assert.Empty(rig.Runner.Jobs);
        Assert.Empty((await rig.Change(change)).Agents);
    }

    [Fact]
    public async Task ARemovedEngineLeavesEveryAgentAndItsRunnerForgetsIt()
    {
        await using Rig rig = await Rig.Create();
        string other = await rig.AddEngine("Other");
        string agent = await rig.AddAgent("Two", "owner", [[rig.EngineId, other], [other]]);

        await rig.Send("owner", new RemoveEngine { EngineId = other });

        AgentView view = (await rig.Send("owner", new GetAgents())).Agents.Single(item => item.Agent.Id == agent);
        Assert.Equal(rig.EngineId, Assert.Single(Assert.Single(view.Agent.Groups)).EngineId);
        RunnerJob forget = Assert.Single(rig.Runner.Controls, control => control.Kind == RunnerJobKind.Forget);
        Assert.Equal(other, forget.EngineId);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemoveEngine { EngineId = other }));
    }

    [Fact]
    public async Task ATitleBeingWrittenDoesNotKeepItsEngine()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        RigJob title = rig.Job(change, JobKind.Title);

        await rig.Send("owner", new RemoveEngine { EngineId = rig.EngineId });

        Assert.Empty(await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Jobs.ToList()));
        Assert.Contains(rig.Runner.Cancels, job => job == title.JobId);
        Assert.True(await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.NeedsTitle));
    }

    [Fact]
    public async Task AnAgentShowsUsageAgainstTheLimitThatHoldsForWhoLooks()
    {
        await using Rig rig = await Rig.Create();
        Used(rig, 50);
        await rig.Send("owner", Save(rig, (await Engine(rig)) with { LimitPercent = 90, SharedPercent = 60 }));
        await rig.Send("owner", new ReadEngineUsage { EngineId = rig.EngineId });
        string change = await rig.Report();

        AgentUsage owner = (await rig.Change(change)).Agent!.Usage;
        AgentUsage developer = (await rig.Change(change, "developer")).Agent!.Usage;

        Assert.Equal(55, Assert.Single(Assert.Single(Assert.Single(owner.Groups).Engines).Windows).Percent);
        Assert.Equal(83, Assert.Single(Assert.Single(Assert.Single(developer.Groups).Engines).Windows).Percent);
        Assert.Null((await rig.Change(change, "reporter")).Agent);
    }

    [Fact]
    public async Task WorkForOthersStopsAtTheSharedLimitAndTheOwnersGoesOn()
    {
        await using Rig rig = await Rig.Create();
        Used(rig, 70);
        await rig.Send("owner", Save(rig, (await Engine(rig)) with { LimitPercent = 90, SharedPercent = 60 }));
        await rig.Send("owner", new ReadEngineUsage { EngineId = rig.EngineId });
        string change = await rig.Report();
        string own = await rig.Report();

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Send("owner", new SendPrompt { ChangeId = own, Text = "Fix that." });

        ChangeView waiting = await rig.Change(change);
        Assert.Equal((ChangeState.Paused, "Waiting: at the usage limit."), (waiting.Summary.State, waiting.Pause!.Reason));
        Assert.True((await rig.Change(change, "developer")).Agent!.Usage.IsAtLimit);
        Assert.Equal(ChangeState.Working, (await rig.Change(own)).Summary.State);
    }

    [Theory]
    [InlineData(60, 70)]
    [InlineData(null, 101)]
    [InlineData(null, 0)]
    public async Task TheSharedLimitIsNoHigherThanTheOwners(int? own, int shared)
    {
        await using Rig rig = await Rig.Create();
        EngineInfo engine = await Engine(rig);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, engine with { LimitPercent = own, SharedPercent = shared })));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, engine with { LimitTokens = 10, SharedTokens = 20 })));

        Assert.Null((await Engine(rig)).SharedPercent);
    }

    [Fact]
    public async Task UsageOfAnAgentIsReadAnewAtMostOnceAMinute()
    {
        await using Rig rig = await Rig.Create();
        Used(rig, 10);
        string change = await rig.Report();
        ReadAgentUsage read = new() { SuiteId = rig.SuiteId, AgentId = rig.AgentId };
        int Asked() => rig.Runner.Asked.Count(query => query.Kind == RunnerQueryKind.Usage);
        async Task<double> Shown() => Assert.Single((await rig.Change(change)).Agent!.Usage.Groups[0].Engines[0].Windows).Percent;

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", read));
        int unasked = Asked();
        await rig.Send("developer", read);
        Used(rig, 20);
        await rig.Send("developer", read);
        double held = await Shown();
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        await rig.Send("developer", read);

        Assert.Equal((0, 10d, 20d, 2), (unasked, held, await Shown(), Asked()));
    }

    [Fact]
    public async Task EnginesAreShownWithoutAskingTheProvidersWhichEachIsReadFromApart()
    {
        await using Rig rig = await Rig.Create();
        Used(rig, 30);

        EngineInfo shown = await Engine(rig);
        int asked = rig.Runner.Asked.Count;
        await rig.Send("owner", new ReadEngineUsage { EngineId = rig.EngineId });
        await rig.Send("owner", new ReadEngineUsage { EngineId = rig.EngineId });

        Assert.Equal(0, asked);
        Assert.True(shown.ReadsUsage);
        Assert.Empty(shown.Usage);
        Assert.Equal(30, Assert.Single((await Engine(rig)).Usage).Percent);
        Assert.Single(rig.Runner.Asked);
    }

    [Fact]
    public async Task UsageThatCannotBeReadIsSaidAndOnlyTheOwnerHasAnEngineRead()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.Answers[RunnerQueryKind.Usage] = query => new() { QueryId = query.Id, Problem = "Signed out." };
        ReadEngineUsage read = new() { EngineId = rig.EngineId };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", read));
        int asked = rig.Runner.Asked.Count;

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", read));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", read with { EngineId = "none" }));
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task WhatTheProviderLastListedIsKeptForWhileTheRunnerIsAway()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.Answers[RunnerQueryKind.Models] = query => new() { QueryId = query.Id, Models = new() { Models = [new() { Name = "newest", Efforts = ["low"] }] } };
        ListEngineModels list = new() { RunnerId = rig.Runner.Id, Provider = ProviderKind.Claude, EngineId = rig.EngineId };

        await rig.Send("owner", list);
        rig.Runner.IsAway = true;
        rig.Time.Pass(TimeSpan.FromMinutes(5));

        Assert.Equal("newest", Assert.Single((await rig.Send("owner", list)).Models).Name);
        Assert.Equal("newest", Assert.Single(Assert.Single((await rig.Send("owner", new GetAgents())).Engines).Models).Name);
    }

    [Fact]
    public async Task ALocalModelNeedsTheAddressOfItsServer()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, Added(ProviderKind.Local))));
        await rig.Send("owner", Save(rig, Added(ProviderKind.Local) with { Server = "http://localhost:11434" }));

        Assert.Equal("http://localhost:11434", (await Engine(rig, "Other")).Server);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("typed-key")]
    public async Task ModelsAreAskedForWithTheKeyGivenWhichTheRunnerTakesForTheOneKept(string? given)
    {
        await using Rig rig = await Rig.Create();

        await rig.Send("owner", new ListEngineModels { RunnerId = rig.Runner.Id, Provider = ProviderKind.Claude, EngineId = rig.EngineId, ApiKey = given });

        RunnerQuery query = Assert.Single(rig.Runner.Asked);
        Assert.Equal((RunnerQueryKind.Models, given, rig.EngineId), (query.Kind, query.ApiKey, query.EngineId));
    }

    [Fact]
    public async Task OnlyAnOwnOnlineRunnerAndAnOwnEngineAreAskedAbout()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig others = await RunnerRig.Register(rig, "developer", "Theirs");
        string theirs = await rig.AddEngine("Theirs", "developer", others.Id);
        RunnerRig own = await RunnerRig.Register(rig, "owner");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new ListEngineModels { RunnerId = others.Id, Provider = ProviderKind.Claude }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new ListEngineModels { RunnerId = own.Id, Provider = ProviderKind.Claude, EngineId = theirs }));
        rig.Time.Pass(TimeSpan.FromMinutes(5));
        ModelList list = await rig.Send("owner", new ListEngineModels { RunnerId = own.Id, Provider = ProviderKind.Claude });

        Assert.Equal("Laptop is not online.", list.Problem);
    }

    [Theory]
    [InlineData("high", "high")]
    [InlineData("max", "medium")]
    [InlineData(null, "medium")]
    public void AnEffortNotAllowedGivesWayToMedium(string? wanted, string expected)
        => Assert.Equal(expected, new ModelOption { Name = "opus", Efforts = ["low", "medium", "high"] }.EffortFor(wanted));

    [Fact]
    public async Task AnEngineTakesOnePromptAtATimeUnlessThatIsTurnedOff()
    {
        await using Rig rig = await Rig.Create();
        string id = await rig.AddEngine("Local", provider: ProviderKind.Local);
        EngineInfo first = await Engine(rig, "Local");

        await rig.Send("owner", Save(rig, first with { Server = "http://localhost:11434", IsOnePromptAtATime = false }));
        string agent = await rig.AddAgent("Mine", "owner", [[id]]);
        string change = await rig.Report();
        await rig.Send("owner", new SetAgent { ChangeId = change, AgentId = agent });
        await rig.Send("owner", new SendPrompt { ChangeId = change, Text = "Fix it." });

        Assert.True(first.IsOnePromptAtATime);
        Assert.False((await Engine(rig, "Local")).IsOnePromptAtATime);
        Assert.False(rig.Job(change).Handed.IsOnePromptAtATime);
    }
}
