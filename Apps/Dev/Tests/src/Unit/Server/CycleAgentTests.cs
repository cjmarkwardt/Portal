namespace Markwardt.Portal.Dev.Tests;

public sealed class CycleAgentTests
{
    [Fact]
    public async Task ACyclesChangesGoToItsAgentsInTurnSkippingOneThatCannotWork()
    {
        await using Rig rig = await Rig.Create();
        (string first, string one) = (rig.AgentId, rig.EngineId);
        (string second, string two) = await Add(rig, "B");
        (string third, string three) = await Add(rig, "C");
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
        (string first, string one) = await Add(rig, "B");
        (string second, string two) = await Add(rig, "C");
        await Save(rig, [[first], [second]]);
        await Block(rig, one);

        Assert.Equal(two, await Next(rig));
        await Block(rig, two);
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        await rig.Tick();

        Assert.Single((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes);
        Assert.Equal(CycleState.Waiting, Assert.Single((await rig.Send("developer", new ListCycles { SuiteId = rig.SuiteId })).Cycles).State);
    }

    private static async Task<(string Agent, string Engine)> Add(Rig rig, string name)
    {
        string engine = await rig.AddEngine(name);
        return (await rig.AddAgent(name, "owner", [[engine]]), engine);
    }

    private static Task Block(Rig rig, string engine)
        => rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.BlockedUntil = rig.Time.GetUtcNow().AddDays(1));

    private static async Task Save(Rig rig, IReadOnlyList<IReadOnlyList<string>> agents)
        => await rig.AddCycle(rig.Cycle() with { AgentIds = agents });

    // The change the cycle makes next, finished so that the one after may be made, and the engine it went to.
    private static async Task<string> Next(Rig rig)
    {
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        string change = Assert.Single(await rig.Pick($"Change {rig.Runner.Jobs.Count}")).Id;
        string engine = rig.Job(change).Engine.EngineId;
        await rig.Complete(change);
        return engine;
    }
}
