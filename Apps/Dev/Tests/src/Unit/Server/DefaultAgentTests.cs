namespace Markwardt.Portal.Dev.Tests;

/// <summary>The default agents of a suite and its products, one or several for each use.</summary>
public sealed class DefaultAgentTests
{
    // Gives a use to an agent of a second engine, which tells what went there from the rest.
    private static async Task<(Rig Rig, string Engine)> Set(DefaultUse use)
    {
        Rig rig = await Rig.Create();
        string engine = await rig.AddEngine("Second");
        await Save(rig, use, await rig.AddAgent("Other", "owner", [[engine]]));
        return (rig, engine);
    }

    private static Task Save(Rig rig, DefaultUse use, string? agent, string? product = null, string user = "owner")
        => rig.Send(user, new SaveAgentDefault { SuiteId = rig.SuiteId, ProductId = product, Default = new() { Use = use, Groups = agent is null ? [] : [[agent]] } });

    private static async Task<string> Asked(Rig rig, string change, string? chat = null, string? agent = null)
    {
        int before = rig.Runner.Jobs.Count;
        await rig.Send("developer", new AskSideChat { ChangeId = change, ChatId = chat, Text = "Why?", AgentId = agent });
        return rig.Runner.Jobs.Skip(before).Single(job => job.Kind == JobKind.Chat).Engine.EngineId;
    }

    [Fact]
    public async Task MergesGoToTheirAgentAndTheWorkStaysWhereItWas()
    {
        (Rig rig, string engine) = await Set(DefaultUse.Merges);
        await using Rig owned = rig;

        string change = await rig.Merged();

        Assert.Equal((rig.EngineId, engine), (rig.Job(change).Engine.EngineId, rig.Job(change, JobKind.Merge).Engine.EngineId));
    }

    [Fact]
    public async Task ReleasesAreSummarizedByTheirAgent()
    {
        (Rig rig, string engine) = await Set(DefaultUse.Releases);
        await using Rig owned = rig;
        await rig.Merged();

        await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "Notes" });

        Assert.Equal(engine, rig.Runner.Jobs.Single(job => job.Kind == JobKind.Highlights).Engine.EngineId);
        Assert.Equal(ReleaseStep.Build, Assert.Single(rig.Runner.Scripts).Step);
    }

    [Fact]
    public async Task TitlesAreWrittenByTheirAgent()
    {
        (Rig rig, string engine) = await Set(DefaultUse.TitlesAndLabels);
        await using Rig owned = rig;

        string change = await rig.Report();

        Assert.Equal(engine, rig.Job(change, JobKind.Title).Engine.EngineId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HelpAndLabelSuggestionsAreAskedOfTheirAgent(bool isHelp)
    {
        (Rig rig, string engine) = await Set(isHelp ? DefaultUse.Help : DefaultUse.LabelSuggestions);
        await using Rig owned = rig;
        rig.Runner.Answers[RunnerQueryKind.Ask] = query => new() { QueryId = query.Id, Text = isHelp ? "{\"answer\":\"So.\"}" : "{\"labels\":[]}" };

        if (isHelp)
        {
            await rig.Send("developer", new AskHelp { SuiteId = rig.SuiteId, Text = "How?" });
            await rig.Settle();
        }
        else
        {
            await rig.Send("manager", new SuggestLabels { SuiteId = rig.SuiteId });
        }

        Assert.Equal(engine, Assert.Single(rig.Runner.Questions).EngineId);
    }

    [Fact]
    public async Task ACycleWithoutAgentsOfItsOwnUsesThatOfMissions()
    {
        (Rig rig, string engine) = await Set(DefaultUse.Missions);
        await using Rig owned = rig;
        await rig.AddCycle();

        ChangeSummary change = Assert.Single(await rig.Pick("Tidy up"));

        Assert.Equal((engine, engine), (rig.Planned().Engine.EngineId, rig.Job(change.Id).Engine.EngineId));
    }

    [Fact]
    public async Task ASideChatTakesTheAgentPickedForItElseTheDefaultElseTheChanges()
    {
        await using Rig rig = await Rig.Create();
        string second = await rig.AddEngine("Second");
        string third = await rig.AddEngine("Third");
        string changes = await rig.AddAgent("Changes", "owner", [[second]]);
        string chats = await rig.AddAgent("Chats", "owner", [[third]]);
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = changes });

        string without = await Asked(rig, change);
        await Save(rig, DefaultUse.SideChats, chats);
        string with = await Asked(rig, change);
        string picked = await Asked(rig, change, agent: rig.AgentId);

        Assert.Equal((second, third, rig.EngineId), (without, with, picked));
        Assert.Equal([[chats]], (await rig.Change(change, "developer")).SideChatAgentIds);
    }

    [Fact]
    public async Task AProductsOwnComesBeforeTheSuitesAndOneLeftEmptyTakesTheNewChangesAgent()
    {
        await using Rig rig = await Rig.Create();
        string merges = await rig.AddEngine("Merges");
        string own = await rig.AddEngine("Own");
        string suites = await rig.AddAgent("Merges", "owner", [[merges]]);
        string products = await rig.AddAgent("Own", "owner", [[own]]);
        async Task<(string Work, string Merge)> Done()
        {
            string change = await rig.Merged();
            return (rig.Job(change).Engine.EngineId, rig.Job(change, JobKind.Merge).Engine.EngineId);
        }

        (string, string) usual = await Done();
        await Save(rig, DefaultUse.NewChanges, products, rig.ProductId);
        (string, string) product = await Done();
        await Save(rig, DefaultUse.Merges, suites);
        (string, string) suite = await Done();
        await Save(rig, DefaultUse.Merges, products, rig.ProductId);
        (string, string) both = await Done();
        await Save(rig, DefaultUse.Merges, null, rig.ProductId);
        await Save(rig, DefaultUse.NewChanges, null, rig.ProductId);

        Assert.Equal(((rig.EngineId, rig.EngineId), (own, own), (own, merges), (own, own), (rig.EngineId, merges)), (usual, product, suite, both, await Done()));
    }

    [Fact]
    public async Task SeveralAgentsTakeTurnsAndTheNextGroupServesOnlyWhenNoneOfThemCan()
    {
        await using Rig rig = await Rig.Create();
        string second = await rig.AddEngine("Second");
        string third = await rig.AddEngine("Third");
        string two = await rig.AddAgent("Two", "owner", [[second]]);
        string three = await rig.AddAgent("Three", "owner", [[third]]);
        await rig.Send("owner", new SaveAgentDefault { SuiteId = rig.SuiteId, Default = new() { Use = DefaultUse.TitlesAndLabels, Groups = [[rig.AgentId, two], [three]] } });
        async Task<string> Next() => rig.Job(await rig.Report(), JobKind.Title).Engine.EngineId;

        List<string> used = [await Next(), await Next(), await Next()];
        await rig.Store.Run(() =>
        {
            foreach (string engine in (string[])[rig.EngineId, second])
            {
                rig.Store.Global.Engines.Find(engine)!.BlockedUntil = rig.Time.GetUtcNow().AddDays(1);
            }
        });
        used.Add(await Next());

        Assert.Equal([rig.EngineId, second, rig.EngineId, third], used);
    }

    [Theory]
    [InlineData("manager", true)]
    [InlineData("developer", false)]
    [InlineData("reporter", false)]
    public async Task WhoManagesTheAgentsSetsThem(string user, bool may)
    {
        await using Rig rig = await Rig.Create();

        Exception? refused = await Record.ExceptionAsync(() => Save(rig, DefaultUse.Merges, rig.AgentId, user: user));

        Assert.Equal(may, refused is null);
        Assert.Equal(may, (await rig.Send("owner", new GetSuiteAgents { SuiteId = rig.SuiteId })).Defaults.Any(item => item.Use == DefaultUse.Merges && item.Groups.Count > 0));
    }

    [Fact]
    public async Task WhatCannotBeADefaultIsRefused()
    {
        await using Rig rig = await Rig.Create();
        string unshared = await rig.AddAgent("Own", "owner", [[rig.EngineId]], false);
        string second = await rig.AddAgent("Second", "owner", [[rig.EngineId]]);

        await Assert.ThrowsAsync<DevException>(() => Save(rig, DefaultUse.Merges, unshared));
        await Assert.ThrowsAsync<DevException>(() => Save(rig, DefaultUse.Merges, "gone"));
        await Assert.ThrowsAsync<DevException>(() => Save(rig, DefaultUse.Merges, rig.AgentId, "gone"));
        await Assert.ThrowsAsync<DevException>(() => Save(rig, DefaultUse.Help, rig.AgentId, rig.ProductId));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SaveAgentDefault { SuiteId = rig.SuiteId, Default = new() { Use = DefaultUse.NewChanges, Groups = [[rig.AgentId, second]] } }));
    }

    [Fact]
    public async Task ARemovedAgentLeavesTheDefaults()
    {
        (Rig rig, string _) = await Set(DefaultUse.Merges);
        await using Rig owned = rig;
        string other = (await rig.Send("owner", new GetSuiteAgents { SuiteId = rig.SuiteId })).Agents.Single(agent => agent.Agent.Name == "Other").Agent.Id;
        await Save(rig, DefaultUse.Missions, other, rig.ProductId);

        await rig.Send("owner", new RemoveAgent { SuiteId = rig.SuiteId, AgentId = other });

        SuiteAgentsView view = await rig.Send("owner", new GetSuiteAgents { SuiteId = rig.SuiteId });
        Assert.DoesNotContain(view.Defaults.Concat(view.Products.SelectMany(product => product.Defaults)).SelectMany(item => item.Groups).SelectMany(group => group), id => id == other);
    }
}
