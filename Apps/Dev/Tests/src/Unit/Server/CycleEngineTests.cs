namespace Markwardt.Portal.Dev.Tests;

public sealed class CycleEngineTests
{
    [Fact]
    public async Task ACyclesChangesGoToItsEnginesInTurnSkippingOneThatCannotWork()
    {
        await using Rig rig = await Rig.Create();
        string first = (await rig.Send("owner", new GetEngines { SuiteId = rig.SuiteId })).Engines[0].Id;
        string second = await Add(rig, "B");
        string third = await Add(rig, "C");
        await Save(rig, [first, second, third]);

        List<string> made = [await Next(rig), await Next(rig)];
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Engines.Single(engine => engine.Id == third).BlockedUntil = rig.Time.GetUtcNow().AddDays(1));
        made.Add(await Next(rig));
        made.Add(await Next(rig));

        Assert.Equal([first, second, first, second], made);
    }

    [Fact]
    public async Task ACycleWaitsOnlyWhenNoneOfItsEnginesCanWork()
    {
        await using Rig rig = await Rig.Create();
        string only = await Add(rig, "B");
        await Save(rig, [only]);
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Engines.Single(engine => engine.Id == only).BlockedUntil = rig.Time.GetUtcNow().AddDays(1));

        await rig.Tick();

        Assert.Empty((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }

    private static async Task<string> Add(Rig rig, string name)
        => (await rig.Send("owner", new SaveEngine { SuiteId = rig.SuiteId, Engine = new() { Id = "", Name = name, Provider = ProviderKind.Claude } })).Id;

    private static async Task Save(Rig rig, IReadOnlyList<string> engines)
        => await rig.Send("developer", new SaveCycle { Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 1, EngineIds = engines } });

    // The change the cycle makes next, finished so that the one after may be made, and the engine it went to.
    private static async Task<string> Next(Rig rig)
    {
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        await rig.Tick();
        string change = (await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes.OrderByDescending(item => item.Number).First().Id;
        string engine = rig.Job(change).Engine.EngineId;
        await rig.Complete(change);
        return engine;
    }
}
