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

    private static async Task<EngineInfo> Engine(Rig rig, string name)
        => (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines.Single(engine => engine.Name == name);

    [Fact]
    public async Task ANewSuiteOffersEveryFamilyAtItsNewest()
    {
        await using Rig rig = await Rig.Create();
        Offer(rig);

        string suite = (await rig.Send("owner", new CreateSuite { Name = "Next", Location = Path.Combine(rig.Folder, "next") })).Id;

        EnginesView view = await rig.Send("owner", new GetEngines { SuiteId = suite });
        Assert.Equal(["opus"], Assert.Single(view.Engines).Models.Select(model => model.Name));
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
}
