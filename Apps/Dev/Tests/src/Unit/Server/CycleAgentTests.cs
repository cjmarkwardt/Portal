namespace Markwardt.Portal.Dev.Tests;

public sealed class CycleAgentTests
{
    [Fact]
    public async Task ACyclesChangesGoToItsAgentsInTurnSkippingOneThatCannotWork()
    {
        await using Rig rig = await Rig.Create();
        (AgentPick first, string one) = (rig.Agent, rig.EngineId);
        (AgentPick second, string two) = await Add(rig, "B");
        (AgentPick third, string three) = await Add(rig, "C");
        await Save(rig, [[first, second, third]]);

        List<string> made = [await Next(rig), await Next(rig)];
        await Block(rig, three);
        made.Add(await Next(rig));
        made.Add(await Next(rig));

        Assert.Equal([one, two, one, two], made);
    }

    [Fact]
    public async Task ACycleFallsBackToItsNextGroupAndWaitsOnlyWhenNoneCanWork()
    {
        await using Rig rig = await Rig.Create();
        (AgentPick first, string one) = await Add(rig, "B");
        (AgentPick second, string two) = await Add(rig, "C");
        await Save(rig, [[first], [second]]);
        await Block(rig, one);

        Assert.Equal(two, await Next(rig));
        await Block(rig, two);
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        await rig.Tick();

        Assert.Single((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
    }

    private static async Task<(AgentPick Agent, string Engine)> Add(Rig rig, string name)
    {
        string engine = await rig.AddEngine(name);
        return (await rig.AddAgent(name, "owner", [[engine]]), engine);
    }

    private static Task Block(Rig rig, string engine)
        => rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.BlockedUntil = rig.Time.GetUtcNow().AddDays(1));

    private static async Task Save(Rig rig, IReadOnlyList<IReadOnlyList<AgentPick>> picks)
        => await rig.Send("developer", new SaveCycle { Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 1, Picks = picks } });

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
