namespace Markwardt.Portal.Dev.Tests;

/// <summary>A suite saved when it had engines of its own, loaded by the module that has agents.</summary>
public sealed class AgentUpgradeTests
{
    [Fact]
    public async Task TheServersEnginesGoAndUnfinishedWorkWaitsForAnAgentThenGoesOn()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Send("developer", new SaveCycle { Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", IntervalMinutes = 60 } });
        await rig.Store.Run(() =>
        {
            SuiteState suite = rig.Store.Suite(rig.SuiteId)!;
            suite.Data.AgentsVersion = 0;
            suite.Data.CyclesVersion = 0;
            suite.Data.Engines.Add(new() { Id = "server", Name = "Server", Provider = ProviderKind.Claude, SignInId = "server-sign-in" });
            JobData job = suite.Jobs.Find(suite.Changes.Find(change)!.JobId)!;
            job.ComputerId = null;
            job.EngineId = "server";
        });

        await rig.Restart();

        SuiteState upgraded = await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!);
        ChangeView waiting = await rig.Change(change);
        Assert.Empty(upgraded.Data.Engines);
        Assert.Equal((ChangeState.Paused, "Waiting for an agent."), (waiting.Summary.State, waiting.Pause!.Reason));
        Assert.All(upgraded.Products.SelectMany(product => product.Cycles), cycle => Assert.True(cycle.IsPaused));
        Assert.Superset(new HashSet<string> { nameof(RunProviderAction), nameof(CancelJob) }, rig.Store.Global.Outbox.Select(item => item.Type).ToHashSet());

        await rig.Tick();

        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
        Assert.Equal(rig.EngineId, rig.Job(change).Engine.EngineId);
    }
}
