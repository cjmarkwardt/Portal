namespace Markwardt.Portal.Dev.Tests;

/// <summary>The agents that help others: who may be named, what a job is handed out with and what is taken in of them.</summary>
public sealed class HelperTests
{
    private static AgentInfo With(Rig rig, string name, string engine, string id, bool helpsItself, params string[] helpers)
        => rig.Named(name, [[engine]]) with { Id = id, HelpsItself = helpsItself, Helpers = [.. helpers.Select(helper => new AgentHelper { AgentId = helper, Purpose = "Reviews" })] };

    private static async Task<(string Agent, string Helper, string Engine)> Pair(Rig rig, bool isShared = true, bool helpsItself = false)
    {
        string engine = await rig.AddEngine("Second", provider: ProviderKind.Codex);
        string helper = await rig.AddAgent("Code Reviewer!", "owner", [[engine]], isShared);
        return (await rig.AddAgent(With(rig, "Main", rig.EngineId, "", helpsItself, helper), "owner", isShared), helper, engine);
    }

    private static async Task<(string Change, RigJob Job)> Given(Rig rig, string agent, string user = "developer")
    {
        string change = await rig.Report(user);
        await rig.Send(user, new SetAgent { ChangeId = change, AgentId = agent });
        await rig.Send(user, new SendPrompt { ChangeId = change, Text = "Fix it." });
        return (change, rig.Job(change));
    }

    private static Task Report(Rig rig, RigJob job, params HelperUse[] uses)
        => rig.Get<IRunnerService>().Report(rig.Runner.Id, new() { JobId = job.JobId, HelperUses = uses });

    private static Task Report(Rig rig, RigJob job, HelperTask task)
        => rig.Get<IRunnerService>().Report(rig.Runner.Id, new() { JobId = job.JobId, HelperTask = task });

    private static Task<long> Used(Rig rig, string engine)
        => rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.Uses.Sum(use => use.Tokens));

    [Fact]
    public async Task WorkIsHandedOutWithTheHelpersOfItsAgentAndNoneByDefault()
    {
        await using Rig rig = await Rig.Create();
        (string agent, _, string engine) = await Pair(rig, helpsItself: true);

        RunnerJob plain = (await Given(rig, rig.AgentId)).Job.Handed;
        RunnerJob helped = (await Given(rig, agent)).Job.Handed;

        Assert.Equal((0, false), (plain.Helpers.Count, plain.HelpsItself));
        JobHelper helper = Assert.Single(helped.Helpers);
        Assert.True(helped.HelpsItself);
        Assert.Equal(("Code-Reviewer", "Reviews", "codex", engine, "sonnet", "medium"), (helper.Name, helper.Purpose, helper.Provider, helper.EngineId, helper.Model, helper.Effort));
        Assert.Equal(await rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.SignInId), helper.SignInId);
    }

    [Fact]
    public async Task SideChatsHaveHelpersAndShortQuestionsNone()
    {
        await using Rig rig = await Rig.Create();
        (string agent, _, _) = await Pair(rig, helpsItself: true);
        (string change, _) = await Given(rig, agent);
        await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "How far?" });

        Assert.Single(rig.Job(change, JobKind.Chat).Handed.Helpers);
        Assert.All(rig.Runner.Jobs.Where(job => job.Kind == JobKind.Title), job => Assert.Equal((0, false), (job.Handed.Helpers.Count, job.Handed.HelpsItself)));
    }

    [Fact]
    public async Task AHelperRunsOnItsFirstEngineThatIsThereAndCanBeUsedOrNotAtAll()
    {
        await using Rig rig = await Rig.Create();
        string elsewhere = (await RunnerRig.Register(rig, "owner", "Other")).Id;
        string away = await rig.AddEngine("Away", runnerId: elsewhere);
        string first = await rig.AddEngine("First");
        string second = await rig.AddEngine("Second");

        // One that only names another agent comes down to that one's engines.
        string spare = await rig.AddAgent("Spare", "owner", [[second]]);
        string helper = await rig.AddAgent(rig.Named("Helper", [[away], [first]]) with { Groups = [[new() { EngineId = away }], [new() { EngineId = first }], [new() { AgentId = spare }]] }, "owner");
        string agent = await rig.AddAgent(With(rig, "Main", rig.EngineId, "", false, helper), "owner");
        async Task<string?> Next() => (await Given(rig, agent)).Job.Handed.Helpers.SingleOrDefault()?.EngineId;

        string? usual = await Next();
        await rig.Store.Run(() => rig.Store.Global.Engines.Find(first)!.IsUnready = true);
        string? backup = await Next();
        await rig.Store.Run(() => rig.Store.Global.Engines.Find(second)!.BlockedUntil = rig.Time.GetUtcNow().AddDays(1));
        string? none = await Next();

        Assert.Equal((first, second, null), (usual, backup, none));
    }

    [Fact]
    public async Task HelpersTakeNoSessionAndAreHeldToTheSharedLimitInWorkForOthers()
    {
        await using Rig rig = await Rig.Create();
        (string agent, _, string engine) = await Pair(rig);
        await rig.Store.Run(() =>
        {
            EngineData helping = rig.Store.Global.Engines.Find(engine)!;
            (helping.MaxSessions, helping.SharedTokens) = (1, 100);
        });
        string busy = await rig.AddAgent("Busy", "owner", [[engine]]);
        await Given(rig, busy);

        RigJob job = (await Given(rig, agent)).Job;
        await Report(rig, job, new HelperUse { Name = "Code-Reviewer", Tokens = 100 });

        Assert.Single(job.Handed.Helpers);
        Assert.Empty((await Given(rig, agent)).Job.Handed.Helpers);
        Assert.Single((await Given(rig, agent, "owner")).Job.Handed.Helpers);
    }

    [Fact]
    public async Task AnAgentTakesTheHelpersOfTheOneItBorrowsUnlessItHasItsOwn()
    {
        await using Rig rig = await Rig.Create();
        (string inner, string helper, _) = await Pair(rig);
        string other = await rig.AddAgent("Other", "owner", [[rig.EngineId]]);
        AgentInfo Borrowing(string name) => new() { Id = "", Name = name, Groups = [[new() { AgentId = inner }]] };
        string plain = await rig.AddAgent(Borrowing("Plain"), "owner");
        string own = await rig.AddAgent(Borrowing("Own") with { Helpers = [new() { AgentId = other, Purpose = "Tests" }] }, "owner");
        string suite = (await rig.Send("owner", new SaveAgent { SuiteId = rig.SuiteId, Agent = Borrowing("Team") })).Id;
        async Task<string> Name(string agent) => Assert.Single((await Given(rig, agent)).Job.Handed.Helpers).Name;

        Assert.Equal(("Code-Reviewer", "Other", "Code-Reviewer"), (await Name(plain), await Name(own), await Name(suite)));
        Assert.NotEqual(helper, other);
    }

    [Fact]
    public async Task HelpersNamedAlikeAreToldApart()
    {
        await using Rig rig = await Rig.Create();
        string[] helpers = [await rig.AddAgent("Helper A", "owner", [[rig.EngineId]]), await rig.AddAgent("helper-a", "owner", [[rig.EngineId]]), await rig.AddAgent("審査", "owner", [[rig.EngineId]])];
        string agent = await rig.AddAgent(With(rig, "Main", rig.EngineId, "", false, helpers), "owner");

        Assert.Equal(["Helper-A", "helper-a-2", "helper"], (await Given(rig, agent)).Job.Handed.Helpers.Select(helper => helper.Name));
    }

    [Theory]
    [InlineData("self")]
    [InlineData("gone")]
    [InlineData("theirs")]
    [InlineData("twice")]
    [InlineData("blank")]
    [InlineData("long")]
    [InlineData("many")]
    [InlineData("suite")]
    public async Task WhatCannotHelpIsRefused(string kind)
    {
        await using Rig rig = await Rig.Create();
        string theirs = (await rig.Send("developer", new SaveAgent { Agent = new() { Id = "", Name = "Theirs" } })).Id;
        string mine = await rig.AddAgent("Mine", "owner", [[rig.EngineId]]);
        AgentHelper Helper(string id, string purpose = "Reviews") => new() { AgentId = id, Purpose = purpose };
        IReadOnlyList<AgentHelper> helpers = kind switch
        {
            "self" => [Helper(rig.AgentId)],
            "gone" => [Helper("nothing")],
            "theirs" => [Helper(theirs)],
            "twice" => [Helper(mine), Helper(mine, "Tests")],
            "blank" => [Helper(mine, "  ")],
            "long" => [Helper(mine, new('x', 201))],
            "many" => [.. Enumerable.Range(0, 11).Select(number => Helper($"{number}"))],
            _ => [Helper(mine)],
        };
        AgentInfo agent = kind == "suite"
            ? new() { Id = "", Name = "Team", Groups = [[new() { AgentId = mine }]], Helpers = helpers }
            : rig.Named("Daily", [[rig.EngineId]]) with { Id = rig.AgentId, Helpers = helpers };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SaveAgent { SuiteId = kind == "suite" ? rig.SuiteId : null, Agent = agent }));

        Assert.Empty(await rig.Store.Run(() => rig.Store.Global.Agents.Find(rig.AgentId)!.Helpers));
    }

    [Fact]
    public async Task ASharedAgentIsSavedOnlyWithHelpersThatAreShared()
    {
        await using Rig rig = await Rig.Create();
        string helper = await rig.AddAgent("Helper", "owner", [[rig.EngineId]], false);
        string lent = (await rig.Send("owner", new SaveAgent { Agent = rig.Named("Lent", [[rig.EngineId]]) })).Id;
        string borrowing = await rig.AddAgent(new AgentInfo { Id = "", Name = "Borrowing", Groups = [[new() { AgentId = lent }]] }, "owner");
        SaveAgent direct = new() { Agent = With(rig, "Daily", rig.EngineId, rig.AgentId, false, helper) };
        SaveAgent through = new() { Agent = With(rig, "Lent", rig.EngineId, lent, false, helper) };

        DevException refused = await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", direct));
        DevException lending = await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", through));
        await rig.Send("owner", new AddSuiteAgent { SuiteId = rig.SuiteId, AgentId = helper, IsShared = true });
        await rig.Send("owner", direct);
        await rig.Send("owner", through);

        Assert.Equal("Share Helper with Suite first, since Daily is shared there.", refused.Message);
        Assert.Equal("Share Helper with Suite first, since Borrowing is shared there.", lending.Message);
        Assert.Single((await Given(rig, borrowing)).Job.Handed.Helpers);
    }

    [Fact]
    public async Task SharingAnAgentTakesItsHelpersAlongOnceSaidAndOneThatHelpsStaysShared()
    {
        await using Rig rig = await Rig.Create();

        // Two that help each other, which could not be shared one after the other.
        string one = await rig.AddAgent("One", "owner", [[rig.EngineId]], false);
        string two = await rig.AddAgent(With(rig, "Two", rig.EngineId, "", false, one), "owner", false);
        await rig.Send("owner", new SaveAgent { Agent = With(rig, "One", rig.EngineId, one, false, two) });
        AddSuiteAgent share = new() { SuiteId = rig.SuiteId, AgentId = one, IsShared = true };
        async Task<AgentView> View(string agent) => (await rig.Send("owner", new GetSuiteAgents { SuiteId = rig.SuiteId })).Agents.Single(view => view.Agent.Id == agent);

        IReadOnlyList<string> along = (await View(one)).UnsharedHelpers;
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", share));
        await rig.Send("owner", share with { SharesHelpers = true });

        Assert.Equal(["Two"], along);
        Assert.Equal((true, true), ((await View(one)).IsShared, (await View(two)).IsShared));
        Assert.Empty((await View(one)).UnsharedHelpers);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new AddSuiteAgent { SuiteId = rig.SuiteId, AgentId = two }));
    }

    [Fact]
    public async Task ANewSuiteIsNotSharedAnAgentWithoutItsHelpers()
    {
        await using Rig rig = await Rig.Create();
        (string agent, string helper, _) = await Pair(rig);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new CreateSuite { Name = "Next", AgentIds = [agent] }));

        Assert.NotEmpty((await rig.Send("owner", new CreateSuite { Name = "Next", AgentIds = [agent, helper] })).Id);
        Assert.NotEmpty((await rig.Send("owner", new CreateSuite { Name = "Last", AgentIds = [agent], ShareAgents = false })).Id);
    }

    [Fact]
    public async Task AHelperThatLeftTheSuiteIsLeftOutOfSharedWorkAndADeletedOneOutOfTheAgent()
    {
        await using Rig rig = await Rig.Create();
        (string agent, string helper, _) = await Pair(rig);
        string own = await rig.AddAgent(With(rig, "Own", rig.EngineId, "", false, helper), "owner", false);

        await rig.Send("owner", new RemoveAgent { SuiteId = rig.SuiteId, AgentId = helper });
        IReadOnlyList<JobHelper> shared = (await Given(rig, agent)).Job.Handed.Helpers;
        IReadOnlyList<JobHelper> unshared = (await Given(rig, own, "owner")).Job.Handed.Helpers;

        // What was so before is no reason to refuse another change of the agent.
        await rig.Send("owner", new SaveAgent { Agent = With(rig, "Renamed", rig.EngineId, agent, false, helper) });
        await rig.Send("owner", new RemoveAgent { AgentId = helper });

        Assert.Equal((0, 1), (shared.Count, unshared.Count));
        Assert.Empty(await rig.Store.Run(() => rig.Store.Global.Agents.Find(agent)!.Helpers));
    }

    [Fact]
    public async Task WhatAHelperUsesCountsForItsOwnEngineAndOnlyForOneHandedOut()
    {
        await using Rig rig = await Rig.Create();
        (string agent, _, string engine) = await Pair(rig);
        string other = await rig.AddEngine("Other");
        (string change, RigJob job) = await Given(rig, agent);

        await Report(rig, job, new() { Name = "Code-Reviewer", Tokens = 40, Windows = [new() { Name = "Week", Percent = 30 }] }, new() { Name = "Code-Reviewer", Tokens = -40 }, new() { Name = "Other", Tokens = 500, IsLimit = true });
        await rig.Get<IRunnerService>().Finish(rig.Runner.Id, new() { JobId = job.JobId, Success = false, Error = "It broke.", Tokens = 7, HelperUses = [new() { Name = "Code-Reviewer", Tokens = 2 }] });

        Assert.Equal((42, 7, 0), (await Used(rig, engine), await Used(rig, rig.EngineId), await Used(rig, other)));
        (List<UsageWindow> helping, List<UsageWindow> working, DateTimeOffset? blocked) = await rig.Store.Run(() => (rig.Store.Global.Engines.Find(engine)!.Windows, rig.Store.Global.Engines.Find(rig.EngineId)!.Windows, rig.Store.Global.Engines.Find(other)!.BlockedUntil));
        Assert.Equal(30, Assert.Single(helping).Percent);
        Assert.Empty(working);
        Assert.Null(blocked);
    }

    [Fact]
    public async Task AHelpersEngineAtItsLimitIsLeftOutOfTheNextWorkAndThisGoesOn()
    {
        await using Rig rig = await Rig.Create();
        (string agent, _, string engine) = await Pair(rig);
        (string change, RigJob job) = await Given(rig, agent);
        string direct = await rig.AddAgent("Direct", "owner", [[engine]]);
        RigJob onIt = (await Given(rig, direct)).Job;
        DateTimeOffset resets = rig.Time.GetUtcNow().AddHours(5);

        await Report(rig, job, new HelperUse { Name = "Code-Reviewer", Tokens = 1, IsLimit = true, ResetsAt = resets });
        await rig.Settle();
        ChangeState state = (await rig.Change(change)).Summary.State;
        IReadOnlyList<JobHelper> next = (await Given(rig, agent)).Job.Handed.Helpers;

        Assert.Equal(resets, await rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.BlockedUntil));
        Assert.Equal(ChangeState.Working, state);
        Assert.Empty(next);

        // Work of that engine itself is held, as when it had reached the limit.
        Assert.Contains((onIt.JobId, true), rig.Runner.Pauses);
        Assert.DoesNotContain((job.JobId, true), rig.Runner.Pauses);
    }

    [Fact]
    public async Task TheThreadShowsWhatEachHelperWasGivenAndHowItEnded()
    {
        await using Rig rig = await Rig.Create();
        (string agent, _, _) = await Pair(rig, helpsItself: true);
        (string change, RigJob job) = await Given(rig, agent);

        await Report(rig, job, new HelperTask { Id = "1", Name = "Code-Reviewer", Text = "Review a.txt.\nAll of it.", State = HelperState.Working });
        HelperState before = (await rig.Change(change)).Thread[^1].Helper!.State;
        await Report(rig, job, new HelperTask { Id = "1", Name = "Code-Reviewer", Text = "Something else", State = HelperState.Failed, Problem = new('x', 400) });
        await Report(rig, job, new HelperTask { Id = "2", Text = new('y', 9000), State = HelperState.Working });
        await Report(rig, job, new HelperTask { Id = "3", Name = "Nobody", Text = "Look", State = HelperState.Failed });
        await rig.Complete(job, "Done.");

        IReadOnlyList<ThreadEntry> thread = (await rig.Change(change)).Thread;
        ThreadEntry[] handed = [.. thread.Where(entry => entry.Helper is not null)];
        Assert.Equal(HelperState.Working, before);
        Assert.Equal(2, handed.Length);
        Assert.Equal(("Review a.txt.\nAll of it.", ThreadEntryKind.Status), (handed[0].Text, handed[0].Kind));
        Assert.Equal(("Code Reviewer!", HelperState.Failed, 303), (handed[0].Helper!.AgentName, handed[0].Helper!.State, handed[0].Helper!.Problem!.Length));

        // One that was never said to have ended did so with the work.
        Assert.Equal((8003, null, HelperState.Stopped), (handed[1].Text.Length, handed[1].Helper!.AgentName, handed[1].Helper!.State));
        Assert.Equal(ThreadEntryKind.Summary, thread[^1].Kind);

        await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "How far?" });
        Assert.Contains("Handed by you to the helper Code Reviewer!:\n> Review a.txt.", rig.Job(change, JobKind.Chat).Record, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyTheOwnerSeesWhoHelpsAnAgent()
    {
        await using Rig rig = await Rig.Create();
        (string agent, string helper, _) = await Pair(rig);

        AgentInfo shown = (await rig.Send("owner", new GetAgents())).Agents.Single(view => view.Agent.Id == agent).Agent;
        AgentInfo hidden = (await rig.Send("developer", new GetSuiteAgents { SuiteId = rig.SuiteId })).Agents.Single(view => view.Agent.Id == agent).Agent;

        Assert.Equal(new AgentHelper { AgentId = helper, Purpose = "Reviews" }, Assert.Single(shown.Helpers));
        Assert.Empty(hidden.Helpers);
    }
}
