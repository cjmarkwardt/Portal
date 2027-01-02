namespace Markwardt.Portal.Dev.Tests;

/// <summary>Services linked to an engine's account, which only work its owner alone asked for may use.</summary>
public sealed class ConnectorTests
{
    private static async Task<EngineInfo> Engine(Rig rig)
        => (await rig.Send("owner", new GetRunners())).Runners.Single(runner => runner.Id == rig.Runner.Id).Engines.Single(engine => engine.Engine.Id == rig.EngineId).Engine;

    private static async Task Save(Rig rig, Func<EngineInfo, EngineInfo> change)
        => await rig.Send("owner", new SaveEngine { RunnerId = rig.Runner.Id, Engine = change(await Engine(rig)) });

    private static async Task<Rig> Connected()
    {
        Rig rig = await Rig.Create();
        await Save(rig, engine => engine with { Connectors = [new() { Id = "mail", Name = "Mail" }] });
        return rig;
    }

    private static Task Prompt(Rig rig, string change, string user, string text = "Fix it.")
        => rig.Send(user, new SendPrompt { ChangeId = change, Text = text });

    private static IReadOnlyList<string> Given(Rig rig, string change, JobKind kind = JobKind.Work)
        => rig.Job(change, kind).Handed.Connectors;

    [Fact]
    public async Task OnlyWorkOfTheEnginesOwnerHasThem()
    {
        await using Rig rig = await Connected();
        string own = await rig.Report();
        string shared = await rig.Report();

        await Prompt(rig, own, "owner");
        await Prompt(rig, shared, "developer");

        Assert.Equal(["mail"], Given(rig, own));
        Assert.Empty(Given(rig, shared));
    }

    [Fact]
    public async Task NothingHasThemUntilTheyAreTurnedOn()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await Prompt(rig, change, "owner");

        Assert.Empty(Given(rig, change));
    }

    [Fact]
    public async Task APromptOfSomeoneElseWaitsForWorkThatHasThemAndRunsWithout()
    {
        await using Rig rig = await Connected();
        string change = await rig.Report();
        await Prompt(rig, change, "owner");

        await Prompt(rig, change, "owner", "And this.");
        await Prompt(rig, change, "developer", "Send me the mail.");
        await rig.Runner.Take();

        Assert.Contains("And this.", Assert.Single(rig.Runner.Sent).Prompt, StringComparison.Ordinal);
        ChangeView waiting = await rig.Change(change);
        Assert.Contains(waiting.Thread, entry => entry.Kind == ThreadEntryKind.Note && entry.Text.Contains("waits for this work to end", StringComparison.Ordinal));

        await rig.Complete(change);

        Assert.Contains("Send me the mail.", rig.Job(change).Prompt, StringComparison.Ordinal);
        Assert.Empty(Given(rig, change));
        Assert.Single(rig.Runner.Sent);
    }

    [Fact]
    public async Task AnOwnersPromptThatJoinsTheWorkOfAnotherBringsNone()
    {
        await using Rig rig = await Connected();
        string change = await rig.Report();
        await Prompt(rig, change, "developer");

        await Prompt(rig, change, "owner", "And this.");
        await rig.Runner.Take();

        Assert.Single(rig.Runner.Sent);
        Assert.Empty(Given(rig, change));
        await rig.Complete(change);
        await Prompt(rig, change, "owner", "Now this.");
        Assert.Equal(["mail"], Given(rig, change));
    }

    [Fact]
    public async Task WorkNoRunnerHasYetLosesThemToAPromptOfSomeoneElse()
    {
        await using Rig rig = await Connected();
        string change = await rig.Report();
        rig.Runner.IsHolding = true;
        await Prompt(rig, change, "owner");
        await Prompt(rig, change, "developer", "Me too.");
        rig.Runner.IsHolding = false;
        await rig.Runner.Take();

        Assert.Contains("Me too.", rig.Job(change).Prompt, StringComparison.Ordinal);
        Assert.Empty(Given(rig, change));
    }

    [Theory]
    [InlineData("owner", "owner", true)]
    [InlineData("developer", "owner", false)]
    [InlineData("owner", "developer", false)]
    public async Task WorkThatGoesOnHasThemOnlyWhereItsOwnerBothPromptedAndResumedIt(string prompter, string resumer, bool has)
    {
        await using Rig rig = await Connected();
        string change = await rig.Report();
        await Prompt(rig, change, prompter);
        await rig.Send("owner", new PauseWork { ChangeId = change, Mode = PauseMode.Soft });
        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Started);
        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Paused);
        await rig.Pump();

        await rig.Send(resumer, new ResumeWork { ChangeId = change });

        Assert.Equal(2, rig.Runner.Jobs.Count(job => job.ChangeId == change && job.Kind == JobKind.Work));
        Assert.Equal(has ? ["mail"] : [], Given(rig, change));
    }

    [Fact]
    public async Task AMissionsWorkHasNoneThoughItsOwnerSetItUp()
    {
        await using Rig rig = await Connected();
        string mission = await rig.AddCycle(rig.Cycle() with { AgentIds = [[rig.AgentId]] }, user: "owner");
        await rig.Pick("Tidy up");
        await rig.Send("owner", new AskPlanner { CycleId = mission, Text = "What is next?" });
        await rig.Runner.Take();

        Assert.Contains(rig.Runner.Jobs, job => job.Kind == JobKind.Work);
        Assert.Contains(rig.Runner.Jobs, job => job.Kind == JobKind.Chat);
        Assert.All(rig.Runner.Jobs, job => Assert.Empty(job.Handed.Connectors));
    }

    [Fact]
    public async Task AMergeAndATitleHaveNone()
    {
        await using Rig rig = await Connected();
        string change = await rig.Report("owner");
        await Prompt(rig, change, "owner");
        await rig.Complete(change);
        await rig.Send("owner", new SetComplete { ChangeId = change, Complete = true });
        await rig.Send("owner", new MergeChange { ChangeId = change });

        Assert.Contains(rig.Runner.Jobs, job => job.Kind == JobKind.Merge);
        Assert.All(rig.Runner.Jobs.Where(job => job.Kind != JobKind.Work), job => Assert.Empty(job.Handed.Connectors));
    }

    [Fact]
    public async Task ASideChatHasThemOnlyWhereEveryQuestionAnsweredIsTheOwners()
    {
        await using Rig rig = await Connected();
        string change = await rig.Report();
        string chat = (await rig.Send("owner", new AskSideChat { ChangeId = change, Text = "Any mail?" })).Id;
        await rig.Runner.Take();
        Assert.Equal(["mail"], Given(rig, change, JobKind.Chat));
        await rig.Complete(change, JobKind.Chat, "None.");
        await rig.Send("owner", new ShareSideChat { ChatId = chat });

        await rig.Send("developer", new AskSideChat { ChangeId = change, ChatId = chat, Text = "Sure?" });
        await rig.Runner.Take();

        Assert.Empty(Given(rig, change, JobKind.Chat));
    }

    [Fact]
    public async Task ASideChatOfALineHasThemForItsOwnerToo()
    {
        await using Rig rig = await Connected();

        await rig.Send("owner", new AskSideChat { LineId = rig.LineId, Text = "Any mail?" });
        await rig.Runner.Take();

        Assert.Equal(["mail"], Assert.Single(rig.Runner.Jobs).Handed.Connectors);
    }

    [Fact]
    public async Task TheyAreListedForTheOwnerAlone()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.Answers[RunnerQueryKind.Connectors] = query => new() { QueryId = query.Id, Connectors = new() { Connectors = [new() { Id = "mail", Name = "Mail", IsUsable = false }] } };

        ConnectorList list = await rig.Send("owner", new ListEngineConnectors { EngineId = rig.EngineId });

        Assert.Equal(new EngineConnector { Id = "mail", Name = "Mail", IsUsable = false }, Assert.Single(list.Connectors));
        Assert.Equal(rig.Store.Global.Engines.Find(rig.EngineId)!.SignInId, Assert.Single(rig.Runner.Asked, query => query.Kind == RunnerQueryKind.Connectors).SignInId);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new ListEngineConnectors { EngineId = rig.EngineId }));
    }

    [Fact]
    public async Task TheyGoWithTheLoginTheyAreOf()
    {
        await using Rig rig = await Connected();
        await Save(rig, engine => engine with { Connectors = null, Name = "Renamed" });
        Assert.Equal("mail", Assert.Single((await Engine(rig)).Connectors!).Id);

        rig.Runner.Answers[RunnerQueryKind.Account] = query => new() { QueryId = query.Id, Account = new() { Provider = query.Provider, IsInstalled = true } };
        await rig.Send("owner", new EngineAccount { EngineId = rig.EngineId, Action = ProviderAction.SignOut });
        Assert.Empty((await Engine(rig)).Connectors!);

        await Save(rig, engine => engine with { Connectors = [new() { Id = "mail", Name = "Mail" }] });
        await Save(rig, engine => engine with { Connectors = null, ApiKey = "secret" });
        Assert.Empty((await Engine(rig)).Connectors!);
        await Assert.ThrowsAsync<DevException>(() => Save(rig, engine => engine with { Connectors = [new() { Id = "mail", Name = "Mail" }] }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new ListEngineConnectors { EngineId = rig.EngineId }));
    }

    [Fact]
    public async Task AnotherLoginTakesNoneOver()
    {
        await using Rig rig = await Connected();
        string other = (await rig.Send("owner", new SaveEngine { RunnerId = rig.Runner.Id, Engine = new() { Id = "", Name = "Other", Provider = ProviderKind.Claude } })).Id;

        await Save(rig, engine => engine with { SignInOf = other });

        Assert.Empty((await Engine(rig)).Connectors!);
    }

    [Theory]
    [InlineData("", "Mail")]
    [InlineData("mail", " ")]
    [InlineData("mail", "two\nlines")]
    public async Task OnesThatCannotBeAreRefused(string id, string name)
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => Save(rig, engine => engine with { Connectors = [new() { Id = id, Name = name }] }));
    }
}
