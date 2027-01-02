namespace Markwardt.Portal.Dev.Tests;

/// <summary>Helpers from the setting of an agent to a real worker and back, each on an engine of its own.</summary>
public sealed class HelperFlowTests
{
    private static Task<long> Used(Rig rig, string engine)
        => rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.Uses.Sum(use => use.Tokens));

    private static async Task<(string Change, string Engine)> Helped(LiveRig live)
    {
        Rig rig = live.Rig;
        string engine = await live.AddEngine("Second");
        string helper = await rig.AddAgent("Reviewer", "owner", [[engine]]);
        string agent = await rig.AddAgent(rig.Named("Main", [[live.EngineId]]) with { HelpsItself = true, Helpers = [new() { AgentId = helper, Purpose = "Reviews" }] }, "owner");
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
        return (change, engine);
    }

    [Fact]
    public async Task ATaskHandedOverShowsInTheThreadAndCountsForTheEngineThatDidIt()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        (string change, string engine) = await Helped(live);
        long before = await Used(rig, live.EngineId);

        ChangeView view = await live.Work(change, "tokens 3\nhand Reviewer 50 Look at a.txt\nhand - 5 Search");

        Assert.Equal((50, 8), (await Used(rig, engine), await Used(rig, live.EngineId) - before));
        Assert.Equal(
            [("Reviewer", "Look at a.txt", HelperState.Done), (null, "Search", HelperState.Done)],
            view.Thread.Where(entry => entry.Helper is not null).Select(entry => (entry.Helper!.AgentName, entry.Text, entry.Helper.State)));

        string chat = (await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "hand Reviewer 7 Look again" })).Id;
        SideChatView? answered = null;
        await live.Until(async () => !(answered = await rig.Send("developer", new GetSideChat { ChatId = chat })).Summary.IsAnswering, "the answer");

        Assert.Equal("Reviewer helped.", answered!.Messages[^1].Text);
        Assert.Equal((57, 8), (await Used(rig, engine), await Used(rig, live.EngineId) - before));
        Assert.Equal(2, (await rig.Change(change)).Thread.Count(entry => entry.Helper is not null));
    }

    [Fact]
    public async Task AHelperAtItsLimitIsLeftOutAndTheWorkGoesOn()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        (string change, string engine) = await Helped(live);

        ChangeView view = await live.Work(change, "refused Reviewer 4 Look at a.txt\nwrite a.txt 1");
        ChangeView next = await live.Work(change, "hand Reviewer 50 Look again");

        Assert.Equal("1", await live.Read("a.txt", change));
        Assert.Equal((HelperState.Failed, "The helper is at its limit."), (view.Thread.Single(entry => entry.Helper is not null).Helper!.State, view.Thread.Single(entry => entry.Helper is not null).Helper!.Problem));
        Assert.NotNull(await rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.BlockedUntil));
        Assert.Equal(4, await Used(rig, engine));
        Assert.Contains("There is no helper Reviewer.", next.Thread[^1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatHelpersUsedIsCountedWhenTheWorkIsStopped()
    {
        await using LiveRig live = await LiveRig.Create();
        Rig rig = live.Rig;
        (string change, string engine) = await Helped(live);

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "hand Reviewer 50 Look at a.txt\nstatus handed\nhand Reviewer 6 Look again\nsleep 30" });
        await live.Until(async () => (await rig.Change(change)).Thread.Count(entry => entry.Helper is { State: HelperState.Done }) == 2, "the helper");
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Hard });
        await live.Until(change, ChangeState.Paused);

        Assert.Equal(56, await Used(rig, engine));
    }
}
