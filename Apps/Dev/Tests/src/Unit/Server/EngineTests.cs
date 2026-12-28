namespace Markwardt.Portal.Dev.Tests;

public sealed class EngineTests
{
    private static void Offer(Rig rig)
        => rig.Worker.Answers[typeof(ListProviderModels)] = _ => new ModelList
        {
            Models = [new() { Name = "opus", Efforts = ["low", "medium", "high"] }, new() { Name = "opus 5.6", Efforts = ["low", "high"] }],
        };

    private static SaveEngine Save(Rig rig, EngineInfo engine, params ModelOption[] models)
        => new() { SuiteId = rig.SuiteId, Engine = engine with { Models = models } };

    private static EngineInfo Added(ProviderKind provider = ProviderKind.Claude)
        => new() { Id = "", Name = "Other", Provider = provider };

    private static async Task<string> Paired(Rig rig, string user, string name)
    {
        string code = (await rig.Send(user, new CreatePairing())).Code;
        string id = (await rig.Get<IRunnerService>().Pair(new() { Code = code, ComputerName = name, Platform = "linux" })).ComputerId;
        rig.Get<IStore>().Global.Computers.Find(id)!.LastSeen = rig.Time.GetUtcNow();
        rig.Get<IStore>().Global.Computers.Find(id)!.IsIsolationReady = true;
        return id;
    }

    // Stands in for the computer's runner: takes the next question with a poll and answers it.
    private static async Task<ModelQuery> Answer(Rig rig, string computer, ModelList models)
    {
        RunnerJobs jobs = await rig.Get<IRunnerService>().Poll(computer, Rig.AppUrl, new() { Version = "1", IsIsolationReady = true });
        ModelQuery query = Assert.Single(jobs.ModelQueries);
        rig.Get<IComputerModels>().Answer(computer, new() { QueryId = query.Id, Models = models });
        return query;
    }

    private static async Task<EngineInfo> Engine(Rig rig, string name)
        => (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines.Single(engine => engine.Name == name);

    [Fact]
    public async Task ANewSuiteHasNoEngineAndItsFirstServerEngineBecomesTheDefault()
    {
        await using Rig rig = await Rig.Create();
        Offer(rig);
        string suite = (await rig.Send("owner", new CreateSuite { Name = "Next", Location = Path.Combine(rig.Folder, "next") })).Id;
        EnginesView empty = await rig.Send("owner", new GetEngines { SuiteId = suite });

        string first = (await rig.Send("owner", new SaveEngine { SuiteId = suite, Engine = new() { Id = "", Name = "First", Provider = ProviderKind.Claude } })).Id;
        await rig.Send("owner", new SaveEngine { SuiteId = suite, Engine = new() { Id = "", Name = "Second", Provider = ProviderKind.Claude } });

        Assert.Equal((0, (string?)null), (empty.Engines.Count, empty.DefaultEngineId));
        Assert.Equal(first, (await rig.Send("owner", new GetEngines { SuiteId = suite })).DefaultEngineId);
    }

    [Fact]
    public async Task NoAiWorkStartsWithoutAnEngine()
    {
        await using Rig rig = await Rig.Create();
        string engine = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0].Id;
        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = engine });

        string change = await rig.Report();
        DevException sent = await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new ReportChange { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Another.", Start = true }));

        Assert.Equal("Add an engine to the suite to start AI work.", sent.Message);
        Assert.Empty(rig.Worker.Of<StartJob>());
        Assert.Empty((await rig.Change(change)).Engines);
    }

    [Fact]
    public async Task EveryEngineCanBeRemovedWithTheDefaultsGoingLast()
    {
        await using Rig rig = await Rig.Create();
        Offer(rig);
        string first = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0].Id;
        string second = (await rig.Send("owner", new SaveEngine { SuiteId = rig.SuiteId, Engine = new() { Id = "", Name = "Other", Provider = ProviderKind.Claude } })).Id;
        await rig.Send("owner", new SaveProductDefaults { ProductId = rig.ProductId, EngineId = first });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = first }));
        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = second });
        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = first });

        EnginesView view = await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId });
        Assert.Equal((0, (string?)null), (view.Engines.Count, view.DefaultEngineId));
        Assert.Null((await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).DefaultEngineId);
    }

    [Fact]
    public async Task ATitleBeingWrittenDoesNotKeepItsEngine()
    {
        await using Rig rig = await Rig.Create();
        string engine = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0].Id;
        string change = await rig.Report();
        StartJob title = rig.Job(change, JobKind.Title);

        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = engine });

        Assert.Empty(await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Jobs.ToList()));
        Assert.Contains(rig.Worker.Of<CancelJob>(), request => request.JobId == title.JobId);
    }

    [Fact]
    public async Task AChangeShowsTheUsageOfItsEngineToThoseWhoMayUseIt()
    {
        await using Rig rig = await Rig.Create();
        UsageWindow session = new() { Name = "Session", Percent = 40, Resets = rig.Time.GetUtcNow().AddHours(2), Length = TimeSpan.FromHours(5) };
        rig.Worker.Answers[typeof(GetUsage)] = _ => new EngineUsage { Windows = [session] };
        EngineInfo engine = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0];
        await rig.Send("owner", new SaveEngine { SuiteId = rig.SuiteId, Engine = engine with { LimitPercent = 80 } });
        await rig.Send("owner", new ReadSuiteEngineUsage { SuiteId = rig.SuiteId, EngineId = engine.Id });
        string change = await rig.Report();
        EngineUse? before = (await rig.Change(change)).Usage;

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });

        EngineUse usage = (await rig.Change(change, "developer")).Usage!;
        Assert.Null(before);
        Assert.Equal(80, usage.LimitPercent);
        Assert.Equal(session, Assert.Single(usage.Windows));
        Assert.Null((await rig.Change(change, "reporter")).Usage);
    }

    [Fact]
    public async Task UsageIsReadAnewForAChangeAtMostOnceAMinute()
    {
        await using Rig rig = await Rig.Create();
        double used = 10;
        rig.Worker.Answers[typeof(GetUsage)] = _ => new EngineUsage { Windows = [new() { Name = "Session", Percent = used }] };
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        ReadEngineUsage read = new() { ChangeId = change };

        await rig.Send("reporter", read);
        int unasked = rig.Worker.Of<GetUsage>().Count();
        await rig.Send("developer", read);
        used = 20;
        await rig.Send("developer", read);
        double held = Assert.Single((await rig.Change(change)).Usage!.Windows).Percent;
        rig.Time.Pass(TimeSpan.FromMinutes(1));
        await rig.Send("developer", read);

        Assert.Equal(0, unasked);
        Assert.Equal(10, held);
        Assert.Equal(20, Assert.Single((await rig.Change(change)).Usage!.Windows).Percent);
        Assert.Equal(2, rig.Worker.Of<GetUsage>().Count());
    }

    [Fact]
    public async Task EnginesAreShownWithoutAskingTheProvidersWhichEachIsReadFromApart()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(GetUsage)] = _ => new EngineUsage { Windows = [new() { Name = "Session", Percent = 30 }] };

        EngineInfo shown = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0];
        int asked = rig.Worker.Of<GetUsage>().Count();
        ReadSuiteEngineUsage read = new() { SuiteId = rig.SuiteId, EngineId = shown.Id };
        await rig.Send("owner", read);
        await rig.Send("owner", read);

        Assert.Equal(0, asked);
        Assert.True(shown.ReadsUsage);
        Assert.Empty(shown.Usage);
        Assert.Equal(30, Assert.Single((await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0].Usage).Percent);
        Assert.Single(rig.Worker.Of<GetUsage>());
    }

    [Fact]
    public async Task UsageThatCannotBeReadIsSaidAndThoseWhoMayNotSeeItHaveNoneRead()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(GetUsage)] = _ => throw new DevException("The worker is away.", 503);
        string engine = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0].Id;
        ReadSuiteEngineUsage read = new() { SuiteId = rig.SuiteId, EngineId = engine };

        await rig.Send("reporter", read);
        int asked = rig.Worker.Of<GetUsage>().Count();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", read));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", read with { EngineId = "none" }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("outsider", read));
        Assert.Equal(0, asked);
    }

    [Theory]
    [InlineData(ProviderKind.Claude)]
    [InlineData(ProviderKind.Codex)]
    public async Task OnlyWhatTheProviderOffersCanBeSaved(ProviderKind provider)
    {
        await using Rig rig = await Rig.Create();
        Offer(rig);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, Added(provider), new ModelOption { Name = "my-own" })));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, Added(provider), new ModelOption { Name = "opus 5.6", Efforts = ["medium"] })));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, Added(provider), new ModelOption { Name = "opus" }, new ModelOption { Name = "opus" })));
        await rig.Send("owner", Save(rig, Added(provider), new ModelOption { Name = "opus", Efforts = ["high", "low"] }, new ModelOption { Name = "opus 5.6" }));

        IReadOnlyList<ModelOption> models = (await Engine(rig, "Other")).Models;
        Assert.Equal(["low", "high"], models[0].Efforts);
        Assert.Equal(["low", "high"], models[1].Efforts);
    }

    [Fact]
    public async Task WhatWasSavedStaysWhenTheProviderCannotBeAsked()
    {
        await using Rig rig = await Rig.Create();
        Offer(rig);
        await rig.Send("owner", Save(rig, Added(), new ModelOption { Name = "opus", Efforts = ["low"] }));
        rig.Worker.Answers[typeof(ListProviderModels)] = _ => throw new DevException("The worker is away.", 503);
        EngineInfo engine = await Engine(rig, "Other");

        await rig.Send("owner", Save(rig, engine with { Name = "Renamed" }, [.. engine.Models]));

        Assert.Equal("opus", Assert.Single((await Engine(rig, "Renamed")).Models).Name);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, engine, new ModelOption { Name = "opus 5.6" })));
    }

    [Fact]
    public async Task TheModelsOfALocalServerAreWrittenByHand()
    {
        await using Rig rig = await Rig.Create();

        await rig.Send("owner", Save(rig, Added(ProviderKind.Local), new ModelOption { Name = "llama3:8b", Efforts = ["low"] }));

        Assert.Equal("llama3:8b", Assert.Single((await Engine(rig, "Other")).Models).Name);
    }

    [Theory]
    [InlineData(null, "saved-key")]
    [InlineData("", null)]
    [InlineData("typed-key", "typed-key")]
    public async Task ModelsAreReadWithTheKeyTheEngineWillHave(string? given, string? used)
    {
        await using Rig rig = await Rig.Create();
        string id = (await rig.Send("owner", Save(rig, Added() with { ApiKey = "saved-key" }))).Id;
        Offer(rig);

        await rig.Send("owner", new ListModels { SuiteId = rig.SuiteId, Provider = ProviderKind.Claude, EngineId = id, ApiKey = given });

        Assert.Equal(used, rig.Worker.Of<ListProviderModels>()[^1].ApiKey);
    }

    [Fact]
    public async Task ALocalEngineHasTheModelsOfItsComputer()
    {
        await using Rig rig = await Rig.Create();
        string computer = await Paired(rig, "owner", "Laptop");
        ModelList sonnet = new() { Models = [new() { Name = "sonnet 5.5", Efforts = ["low", "high"] }] };
        EngineInfo local = Added() with { IsLocal = true, ComputerId = computer };

        Task<ModelList> listing = rig.Send("owner", new ListModels { SuiteId = rig.SuiteId, Provider = ProviderKind.Claude, ComputerId = computer });
        ModelQuery query = await Answer(rig, computer, sonnet);

        Assert.Equal((ProviderKind.Claude, "Laptop"), (query.Provider, query.Place));
        Assert.Equal("sonnet 5.5", Assert.Single((await listing).Models).Name);

        Task<IdResult> saving = rig.Send("owner", Save(rig, local, new ModelOption { Name = "sonnet 5.5", Efforts = ["low"] }));
        await Answer(rig, computer, sonnet);
        await saving;

        Task<IdResult> refused = rig.Send("owner", Save(rig, local with { Name = "Third" }, new ModelOption { Name = "opus" }));
        await Answer(rig, computer, new() { Problem = "Claude is not signed in on Laptop." });

        Assert.Equal("Claude is not signed in on Laptop.", (await Assert.ThrowsAsync<DevException>(() => refused)).Message);
        Assert.DoesNotContain(rig.Worker.Of<ListProviderModels>(), request => request.Place == "Laptop");
    }

    [Fact]
    public async Task OnlyAnOwnOnlineComputerIsAsked()
    {
        await using Rig rig = await Rig.Create();
        string others = await Paired(rig, "developer", "Theirs");
        string own = await Paired(rig, "owner", "Laptop");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new ListModels { SuiteId = rig.SuiteId, Provider = ProviderKind.Claude, ComputerId = others }));
        rig.Time.Pass(TimeSpan.FromMinutes(5));
        ModelList list = await rig.Send("owner", new ListModels { SuiteId = rig.SuiteId, Provider = ProviderKind.Claude, ComputerId = own });

        Assert.Equal("Laptop is not online.", list.Problem);
    }

    [Fact]
    public async Task TheKeyOfAServerEngineIsNotSentToAComputer()
    {
        await using Rig rig = await Rig.Create();
        string id = (await rig.Send("owner", Save(rig, Added() with { ApiKey = "saved-key" }))).Id;
        string computer = await Paired(rig, "owner", "Laptop");

        Task<ModelList> listing = rig.Send("owner", new ListModels { SuiteId = rig.SuiteId, Provider = ProviderKind.Claude, EngineId = id, ComputerId = computer });

        Assert.Null((await Answer(rig, computer, new())).ApiKey);
        await listing;
    }

    [Fact]
    public async Task OnlyWhoSetsUpDevSignsInTheServersProviders()
    {
        await using Rig rig = await Rig.Create();
        ManageProviders request = new() { Action = ProviderAction.SendCode, Provider = ProviderKind.Claude, Code = "a#b" };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", request));
        await rig.Send("owner", request);

        RunProviderAction asked = Assert.Single(rig.Worker.Of<RunProviderAction>());
        Assert.Equal((ProviderAction.SendCode, ProviderKind.Claude, "a#b"), (asked.Action, asked.Provider, asked.Code));
    }

    [Fact]
    public async Task AnEnginesDefaultsAreAmongWhatItAllows()
    {
        await using Rig rig = await Rig.Create();
        Offer(rig);
        ModelOption model = new() { Name = "opus", Efforts = ["low", "high"] };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, Added() with { DefaultModel = "opus 5.6" }, model)));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", Save(rig, Added() with { DefaultModel = "opus", DefaultEffort = "medium" }, model)));
        await rig.Send("owner", Save(rig, Added() with { DefaultModel = "opus", DefaultEffort = "high" }, model));

        EngineInfo saved = await Engine(rig, "Other");
        Assert.Equal(("opus", "high"), (saved.DefaultModel, saved.DefaultEffort));
    }

    [Theory]
    [InlineData("high", "high")]
    [InlineData("max", "medium")]
    [InlineData(null, "medium")]
    public void AnEffortNotAllowedGivesWayToMedium(string? wanted, string expected)
        => Assert.Equal(expected, new ModelOption { Name = "opus", Efforts = ["low", "medium", "high"] }.EffortFor(wanted));
}
