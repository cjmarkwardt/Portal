namespace Markwardt.Portal.Dev.Tests;

/// <summary>What engines of each provider can be set to, and what runners are told of it.</summary>
public sealed class ProviderTests
{
    private static async Task<string> Add(Rig rig, EngineInfo engine)
        => (await rig.Send("owner", new SaveEngine { RunnerId = rig.Runner.Id, Engine = engine })).Id;

    private static EngineInfo New(ProviderKind provider)
        => new() { Id = "", Name = "Other", Provider = provider, Server = provider == ProviderKind.Local ? "http://localhost:11434" : null };

    private static async Task<EngineInfo> Found(Rig rig, string id)
        => (await rig.Send("owner", new GetRunners())).Runners.SelectMany(runner => runner.Engines).Single(engine => engine.Engine.Id == id).Engine;

    private static Task<RunnerJobs> Poll(Rig rig, string version)
        => rig.Get<IRunnerService>().Poll(rig.Runner.Id, Rig.AppUrl, new() { Version = version, IsIsolationReady = true, Engines = -1 });

    private static async Task<string> Work(Rig rig, string engine, string? model, string? effort = null)
    {
        string agent = await rig.AddAgent(new AgentInfo { Id = "", Name = "Chosen", Groups = [[new() { EngineId = engine, Model = model, Effort = effort }]] }, "owner");
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        return change;
    }

    [Fact]
    public async Task CopilotLogsInLikeTheOthersAndSharesItsLogin()
    {
        await using Rig rig = await Rig.Create();

        string first = await Add(rig, New(ProviderKind.Copilot));
        string second = await Add(rig, New(ProviderKind.Copilot) with { SignInOf = first });
        string keyed = await Add(rig, New(ProviderKind.Copilot) with { ApiKey = "token" });
        await rig.Send("owner", new EngineAccount { EngineId = first, Action = ProviderAction.SignIn });

        EngineData Kept(string id) => rig.Store.Global.Engines.Find(id)!;
        Assert.NotNull(Kept(first).SignInId);
        Assert.Equal(Kept(first).SignInId, Kept(second).SignInId);
        Assert.Equal((true, null), (Kept(keyed).HasKey, Kept(keyed).SignInId));
        Assert.Equal("token", Assert.Single(rig.Runner.Asked, query => query.Kind == RunnerQueryKind.Key).ApiKey);
        Assert.Equal(ProviderKind.Copilot, Assert.Single(rig.Runner.Asked, query => query.Kind == RunnerQueryKind.Account).Provider);
        Assert.Contains(rig.Runner.Controls, job => job.Kind == RunnerJobKind.Install && job.Provider == "copilot");
        await Assert.ThrowsAsync<DevException>(() => Add(rig, New(ProviderKind.Copilot) with { SignInOf = rig.EngineId }));
        Assert.Equal((true, false), ((await Found(rig, first)).ReadsUsage, (await Found(rig, keyed)).ReadsUsage));
    }

    [Fact]
    public async Task ARunnerStillToBeUpdatedIsToldNothingItWouldNotUnderstand()
    {
        await using Rig rig = await Rig.Create();
        string copilot = await Add(rig, New(ProviderKind.Copilot));
        rig.Runner.IsHolding = true;
        await Add(rig, New(ProviderKind.Copilot) with { Name = "Third" });
        Task<ConnectorList> asked = rig.Send("owner", new ListEngineConnectors { EngineId = rig.EngineId });
        Task<ModelList> listed = rig.Send("owner", new ListEngineModels { RunnerId = rig.Runner.Id, Provider = ProviderKind.Copilot, EngineId = copilot });

        RunnerJobs early = await Poll(rig, "0.0.1");

        Assert.Equal([rig.EngineId], early.Accounts.Select(account => account.Id));
        Assert.Empty(early.Queries);
        Assert.DoesNotContain(early.Jobs, job => job.Kind == RunnerJobKind.Install);
        Assert.DoesNotContain("copilot", JsonSerializer.Serialize(early, DevJson.Options), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("still to be updated", (await asked).Problem, StringComparison.Ordinal);
        Assert.Contains("still to be updated", (await listed).Problem, StringComparison.Ordinal);

        RunnerJobs updated = await Poll(rig, rig.RunnerVersion);
        Assert.Equal(3, updated.Accounts.Count);
        Assert.Single(updated.Jobs, job => job.Kind == RunnerJobKind.Install);
    }

    [Theory]
    [InlineData(ProviderKind.Claude, "https://router.example/v1", true)]
    [InlineData(ProviderKind.Codex, " http://localhost:8080 ", true)]
    [InlineData(ProviderKind.Claude, "  ", true)]
    [InlineData(ProviderKind.Claude, "router.example", false)]
    [InlineData(ProviderKind.Claude, "ftp://router.example", false)]
    [InlineData(ProviderKind.Claude, "file:///etc/passwd", false)]
    [InlineData(ProviderKind.Claude, "https://me:secret@router.example", false)]
    [InlineData(ProviderKind.Claude, "https://router.example/?key=secret", false)]
    [InlineData(ProviderKind.Copilot, "https://router.example", false)]
    [InlineData(ProviderKind.Local, "https://router.example", false)]
    public async Task OnlyClaudeAndCodexTakeTheAddressOfAProxy(ProviderKind provider, string address, bool isTaken)
    {
        await using Rig rig = await Rig.Create();
        if (!isTaken)
        {
            await Assert.ThrowsAsync<DevException>(() => Add(rig, New(provider) with { Address = address }));
            return;
        }

        string id = await Add(rig, New(provider) with { Address = address });
        string? kept = address.Trim().Length > 0 ? address.Trim() : null;
        string change = await Work(rig, id, "sonnet");
        await rig.Send("owner", new ListEngineModels { RunnerId = rig.Runner.Id, Provider = provider, EngineId = id });

        Assert.Equal(kept, (await Found(rig, id)).Address);
        Assert.Equal(kept, rig.Job(change).Handed.Address);
        Assert.Equal(kept, rig.Runner.Asked.Last(query => query.Kind == RunnerQueryKind.Models).Address);
    }

    [Theory]
    [InlineData(1_023, false)]
    [InlineData(32_768, true)]
    [InlineData(10_000_001, false)]
    public async Task ALocalModelsContextIsWithinReason(int tokens, bool isTaken)
    {
        await using Rig rig = await Rig.Create();
        if (!isTaken)
        {
            await Assert.ThrowsAsync<DevException>(() => Add(rig, New(ProviderKind.Local) with { ContextTokens = tokens }));
            return;
        }

        string id = await Add(rig, New(ProviderKind.Local) with { ContextTokens = tokens });
        string change = await Work(rig, id, "gemma");

        Assert.Equal(tokens, rig.Job(change).Handed.ContextTokens);
    }

    [Fact]
    public async Task ThatARunnerStartsAServerIsOnlyItsToSay()
    {
        await using Rig rig = await Rig.Create();
        string id = await Add(rig, New(ProviderKind.Local) with { StartsServer = true });
        Assert.False((await Found(rig, id)).StartsServer);

        RunnerJobs told = await rig.Get<IRunnerService>().Poll(rig.Runner.Id, Rig.AppUrl, new() { Version = rig.RunnerVersion, IsIsolationReady = true, Engines = -1, Unready = [], Startable = [id] });

        Assert.Equal("http://localhost:11434", told.Accounts.Single(account => account.Id == id).Server);
        Assert.True((await Found(rig, id)).StartsServer);
    }

    [Theory]
    [InlineData("@strong", "@max", true)]
    [InlineData("sonnet", "@low", true)]
    [InlineData("@best", null, false)]
    [InlineData(null, "@extreme", false)]
    public async Task AnAgentTakesTheGeneralChoicesThereAre(string? model, string? effort, bool isTaken)
    {
        await using Rig rig = await Rig.Create();
        if (!isTaken)
        {
            await Assert.ThrowsAsync<DevException>(() => Work(rig, rig.EngineId, model, effort));
            return;
        }

        string change = await Work(rig, rig.EngineId, model, effort);

        Assert.Equal((model, effort), (rig.Job(change).Engine.Model, rig.Job(change).Engine.Effort));
        string local = await Add(rig, New(ProviderKind.Local));
        await Assert.ThrowsAsync<DevException>(() => Work(rig, local, model, effort));
    }

    [Fact]
    public async Task ALimitOnOneModelHoldsForTheGeneralChoiceThatComesToIt()
    {
        await using Rig rig = await Rig.Create();
        UsageWindow opus = new() { Name = "Week (Opus)", Percent = 100, Scope = "Opus", Resets = rig.Time.GetUtcNow().AddDays(2) };
        string change = await Work(rig, rig.EngineId, "@strong");

        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.LimitReached, item => item with { Model = "opus", Windows = [opus] });
        await rig.Pump();

        EngineData engine = rig.Store.Global.Engines.Find(rig.EngineId)!;
        Assert.Null(engine.BlockedUntil);
        Assert.Equal("Opus", Assert.Single(engine.BlockedModels).Scope);
        EngineLimits limits = new(rig.Time);
        Assert.Equal([true, false, false, true], new[] { "@strong", "@fast", null, "opus" }.Select(model => limits.IsOver(engine, true, model)));
    }

    [Fact]
    public async Task WhatTheGeneralChoicesComeToIsReadWithTheModels()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.Answers[RunnerQueryKind.Models] = query => new() { QueryId = query.Id, Models = new() { Models = [new() { Name = "haiku" }, new() { Name = "sonnet" }], General = new Dictionary<string, string> { ["@fast"] = "haiku", ["@balanced"] = "sonnet" } } };

        await rig.Send("owner", new ListEngineModels { RunnerId = rig.Runner.Id, Provider = ProviderKind.Claude, EngineId = rig.EngineId });

        Assert.Equal("haiku", Assert.Single((await rig.Send("owner", new GetAgents())).Engines).General["@fast"]);
        EngineData engine = rig.Store.Global.Engines.Find(rig.EngineId)!;
        UsageWindow sonnet = new() { Name = "Week (Sonnet)", Percent = 1, Scope = "Sonnet" };

        // Where nothing is chosen the balanced one runs.
        Assert.Equal([true, true, false], new[] { null, "@balanced", "@fast" }.Select(model => new EngineLimits(rig.Time).Covers(engine, sonnet, model)));
    }

    [Fact]
    public void AnEngineKeptBeforeReadsAsItWas()
    {
        EngineData engine = JsonSerializer.Deserialize<EngineData>("""{"id":"e","provider":"Local","server":"http://localhost:11434"}""", DevJson.Options)!;

        Assert.Equal((null, null, false), (engine.Address, engine.ContextTokens, engine.StartsServer));
        Assert.Empty(engine.Connectors);
        Assert.Empty(engine.General);
    }
}
