namespace Markwardt.Portal.Dev.Tests;

/// <summary>How many sessions engines and levels run at once, and usage counted while work goes on.</summary>
public sealed class SessionLimitTests
{
    private static async Task<string> Given(Rig rig, AgentPick agent)
    {
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = agent });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        return change;
    }

    private static async Task Cap(Rig rig, string engine, int sessions)
        => await rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.MaxSessions = sessions);

    [Fact]
    public async Task AFullEnginePassesWorkOnAndWorkWaitsForRoomOnceAllAreFull()
    {
        await using Rig rig = await Rig.Create();
        string one = await rig.AddEngine("One");
        string two = await rig.AddEngine("Two");
        await Cap(rig, one, 1);
        await Cap(rig, two, 1);
        AgentPick agent = await rig.AddAgent("Backed", "owner", [[one], [two]]);

        string first = await Given(rig, agent);
        string second = await Given(rig, agent);
        string third = await Given(rig, agent);
        ChangeView waiting = await rig.Change(third);
        await rig.Tick();
        ChangeState still = (await rig.Change(third)).Summary.State;
        await rig.Complete(first);
        await rig.Tick();

        Assert.Equal((one, two), (rig.Job(first).Engine.EngineId, rig.Job(second).Engine.EngineId));
        Assert.Equal((ChangeState.Paused, ChangeState.Paused), (waiting.Summary.State, still));
        Assert.Contains("session limit", waiting.Pause!.Reason);
        Assert.Equal(one, rig.Job(third).Engine.EngineId);
    }

    [Fact]
    public async Task ALevelsLimitHoldsAcrossItsEnginesAndAQueuedPromptIsNotHeldUpByItsOwnChange()
    {
        await using Rig rig = await Rig.Create();
        string one = await rig.AddEngine("One");
        string two = await rig.AddEngine("Two");
        AgentPick agent = await rig.AddAgent("Narrow", "owner", [rig.Level([[one, two]]) with { MaxSessions = 1 }]);

        string first = await Given(rig, agent);
        string second = await Given(rig, agent);
        await rig.Send("developer", new SendPrompt { ChangeId = first, Text = "Then this.", Queue = true });
        await rig.Complete(first);
        ChangeState own = (await rig.Change(first)).Summary.State;
        await rig.Tick();

        Assert.Equal(ChangeState.Working, own);
        Assert.Equal(ChangeState.Paused, (await rig.Change(second)).Summary.State);
    }

    [Fact]
    public async Task AShortQuestionNeitherTakesASessionNorWaitsForOne()
    {
        await using Rig rig = await Rig.Create();
        await Cap(rig, rig.EngineId, 1);
        string first = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = first, Text = "Fix it." });

        string second = await rig.Report(text: "Another thing");

        Assert.Equal(ChangeState.Working, (await rig.Change(first)).Summary.State);
        Assert.Contains(rig.Runner.Jobs, job => job.ChangeId == second && job.Kind == JobKind.Title);
    }

    [Fact]
    public async Task WorkThatRunsPastItsLimitIsCutOffWhileItGoesOn()
    {
        await using Rig rig = await Rig.Create();
        await rig.Store.Run(() => rig.Store.Global.Engines.Find(rig.EngineId)!.LimitTokens = 100);
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        string job = rig.Job(change).JobId;

        await rig.Get<IRunnerService>().Report(rig.Runner.Id, new() { JobId = job, Tokens = 150 });
        await rig.Settle();

        Assert.Contains((job, true), rig.Runner.Pauses);
    }
}
