namespace Markwardt.Portal.Dev.Tests;

/// <summary>How many sessions engines and agents run at once, and usage counted while work goes on.</summary>
public sealed class SessionLimitTests
{
    private static async Task<string> Given(Rig rig, string agent)
    {
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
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
        string agent = await rig.AddAgent("Backed", "owner", [[one], [two]]);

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
    public async Task AnAgentsLimitHoldsAcrossItsEnginesAndAQueuedPromptIsNotHeldUpByItsOwnChange()
    {
        await using Rig rig = await Rig.Create();
        string one = await rig.AddEngine("One");
        string two = await rig.AddEngine("Two");
        string agent = await rig.AddAgent(rig.Named("Narrow", [[one, two]]) with { MaxSessions = 1 }, "owner");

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

    [Theory]
    [InlineData(true, true, "http://localhost:11434/v1", true)]
    [InlineData(true, true, "http://localhost:1234", false)]
    [InlineData(true, false, null, false)]
    [InlineData(false, true, null, false)]
    public async Task ALocalModelThatIsBusyPassesWorkOnWhicheverEngineIsOnIt(bool isHeld, bool isOtherHeld, string? server, bool isPassedOn)
    {
        await using Rig rig = await Rig.Create();
        string one = await rig.AddEngine("One", provider: ProviderKind.Local);
        string other = await rig.AddEngine("Other", provider: ProviderKind.Local);
        string backup = await rig.AddEngine("Backup");
        await rig.Store.Run(() =>
        {
            rig.Store.Global.Engines.Find(one)!.IsOnePromptAtATime = isHeld;
            rig.Store.Global.Engines.Find(other)!.IsOnePromptAtATime = isOtherHeld;
            rig.Store.Global.Engines.Find(other)!.Server = server;
        });

        await Given(rig, await rig.AddAgent("First", "owner", [[other]]));
        string second = await Given(rig, await rig.AddAgent("Second", "owner", [[one], [backup]]));

        Assert.Equal(isPassedOn ? backup : one, rig.Job(second).Engine.EngineId);
    }

    [Fact]
    public async Task WorkWithNowhereElseToGoWaitsForTheLocalModelAndAShortQuestionIsStillGiven()
    {
        await using Rig rig = await Rig.Create();
        string agent = await rig.AddAgent("Local", "owner", [[await rig.AddEngine("One", provider: ProviderKind.Local)]]);
        string first = await Given(rig, agent);
        string second = await Given(rig, agent);
        ChangeView waiting = await rig.Change(second);
        await rig.Send("developer", new AskSideChat { ChangeId = first, Text = "Why?" });
        await rig.Runner.Take();
        await rig.Complete(first);
        await rig.Tick();
        ChangeState behindTheQuestion = (await rig.Change(second)).Summary.State;

        await rig.Complete(first, JobKind.Chat, "Because.");
        await rig.Tick();

        Assert.Equal(("Waiting for the local model.", ChangeState.Paused), (waiting.Pause!.Reason, behindTheQuestion));
        Assert.Equal(ChangeState.Working, (await rig.Change(second)).Summary.State);
    }
}
