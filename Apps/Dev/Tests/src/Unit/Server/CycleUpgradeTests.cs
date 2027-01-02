namespace Markwardt.Portal.Dev.Tests;

/// <summary>Cycles saved with a prompt and an owner, loaded by the module whose missions have a planner.</summary>
public sealed class CycleUpgradeTests
{
    // A suite as the version before left it: two cycles, one on an agent of its owner's alone, and a change of the first.
    private static async Task<(Rig Rig, string Cycle, string Change)> Old()
    {
        Rig rig = await Rig.Create();
        string own = await rig.AddAgent("Own", "owner", [[await rig.AddEngine("Own")]], false);
        string cycle = await rig.AddCycle(rig.Cycle() with { AutoMerge = true }, user: "manager");
        await rig.AddCycle(rig.Cycle("Second"));
        string change = await rig.Report();
        await rig.Store.Run(() =>
        {
            SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
            suite.Data.CyclesVersion = 0;
            ProductData product = suite.Products.Find(rig.ProductId)!;
            product.NextCycle = 0;
            CycleData old = product.Cycles[0];
            (old.Number, old.Text, old.UserId, old.Role, old.Runs, old.LastStart, old.LastChangeId) = (0, "Tidy up.", "developer", Role.Developer, 1, rig.Time.GetUtcNow(), change);
            old.AgentIds = [[own, rig.AgentId], [own]];
            (product.Cycles[1].Number, product.Cycles[1].AutoMerge, product.Cycles[1].Problem, product.Cycles[1].AgentIds) = (0, true, "Whoever set it up may no longer merge.", [[own]]);
            suite.Changes.Find(change)!.CycleId = cycle;
            foreach (CycleData item in product.Cycles)
            {
                suite.CycleRuns.Remove(item.Id);
                suite.Chats.Remove(item.Id);
            }
        });
        return (rig, cycle, change);
    }

    [Fact]
    public async Task ThePromptIsSaidToThePlannerAndUnsharedAgentsAndTheOwnerGo()
    {
        (Rig rig, string cycle, string change) = await Old();
        await using Rig owned = rig;

        await rig.Restart();

        CycleView mission = await rig.Mission(cycle);
        Assert.EndsWith("/missions/1", mission.Summary.Address, StringComparison.Ordinal);
        Assert.Equal([[rig.AgentId]], mission.Info.AgentIds);
        Assert.Equal((1, null, true, 1), (mission.Info.AtOnce, mission.Info.MaxUnmerged, mission.Info.AutoMerge, mission.Summary.Runs));
        SideChatMessage first = Assert.Single(mission.Planner!.Messages);
        Assert.Equal(("Tidy up.", "developer"), (first.Text, first.Author.Id));
        Assert.Equal(change, Assert.Single(mission.Changes).Change!.Id);
        Assert.Equal("developer", (await rig.Change(change)).Summary.Reporter.Id);
        CycleSummary second = (await rig.Send("developer", new ListCycles { SuiteId = rig.SuiteId })).Cycles.Single(item => item.Name == "Second");
        Assert.Equal((CycleState.Paused, "Whoever set it up may no longer merge"), (second.State, second.Why));
        Assert.False((await rig.Mission(second.Id)).Info.AutoMerge);
        CycleData kept = rig.Store.Suite(rig.SuiteId)!.Products.Find(rig.ProductId)!.Cycles[0];
        Assert.Equal(("", "", null), (kept.Text, kept.UserId, kept.LastChangeId));

        // What was its prompt is in the brief before it picks again.
        await rig.Send("developer", new CancelChange { ChangeId = change });
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        await rig.Tick();
        Assert.Contains("> Tidy up.", rig.Planned(JobKind.Brief).Prompt, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.Kind == JobKind.Pick);
    }

    [Fact]
    public async Task NothingIsCarriedOverBeforeTheUpdateStaysAndThenOnce()
    {
        (Rig rig, string cycle, _) = await Old();
        await using Rig owned = rig;
        rig.IsSettled = false;
        await rig.Restart();
        rig.Time.Pass(TimeSpan.FromDays(1));
        await rig.Tick();

        CycleData held = await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Products.Find(rig.ProductId)!.Cycles[0] with { });
        Assert.Equal(("Tidy up.", "developer", 0), (held.Text, held.UserId, held.Number));
        Assert.Empty(rig.Store.Suite(rig.SuiteId)!.CycleRuns);
        rig.IsSettled = true;
        await rig.Get<IPortalModuleHooks>().Settled();
        await rig.Restart();

        Assert.Single((await rig.Mission(cycle)).Planner!.Messages);
        Assert.Equal(2, rig.Store.Suite(rig.SuiteId)!.Products.Find(rig.ProductId)!.NextCycle);
    }
}
