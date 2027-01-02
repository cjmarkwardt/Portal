namespace Markwardt.Portal.Dev.Tests;

public sealed class AutoTests
{
    [Fact]
    public async Task TurningAutoCompleteOnForDoneWorkCompletesNothingUntilMoreWorkEnds()
    {
        await using Rig rig = await Rig.Create();
        string change = await Started(rig);
        await Work(rig, change);

        await Auto(rig, change, complete: true);
        await rig.Tick();
        Assert.Equal(ChangeState.Ready, await State(rig, change));

        await Work(rig, change);
        Assert.Equal(ChangeState.Complete, await State(rig, change));
    }

    [Fact]
    public async Task AutoCompleteTurnedOnDuringWorkActsWhenItEnds()
    {
        await using Rig rig = await Rig.Create();
        string change = await Started(rig);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });

        await Auto(rig, change, complete: true);
        Assert.Equal(ChangeState.Working, await State(rig, change));
        await rig.Complete(change);

        Assert.Equal(ChangeState.Complete, await State(rig, change));
    }

    [Fact]
    public async Task AutoMergeWaitsForTheChangeToBeMarkedComplete()
    {
        await using Rig rig = await Rig.Create();
        string change = await Started(rig);
        await Auto(rig, change, merge: true);

        await Work(rig, change);
        await rig.Tick();
        Assert.Equal(ChangeState.Ready, await State(rig, change));

        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        Assert.Equal(ChangeState.Merging, await State(rig, change));
    }

    [Fact]
    public async Task AChangeMarkedIncompleteKeepsAutoCompleteAndStaysUntilMoreWorkEnds()
    {
        await using Rig rig = await Rig.Create();
        string change = await Started(rig);
        await Auto(rig, change, complete: true);
        await Work(rig, change);

        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = false });
        await rig.Tick();
        ChangeView reopened = await rig.Change(change);
        Assert.Equal((ChangeState.Ready, true), (reopened.Summary.State, reopened.AutoComplete));

        await Work(rig, change);
        Assert.Equal(ChangeState.Complete, await State(rig, change));
    }

    [Fact]
    public async Task AMissionsAutoMergeLeavesItsChangesToBeMarkedComplete()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AutoMerge = true }, user: "manager");
        CycleInfo info = (await rig.Mission(mission)).Info;
        Assert.Equal((false, true), (info.AutoComplete, info.AutoMerge));
        ChangeSummary change = Assert.Single(await rig.Pick("A"));

        await rig.Complete(change.Id);
        await rig.Tick();
        Assert.Equal(ChangeState.Ready, await State(rig, change.Id));

        await rig.Send("developer", new SetComplete { ChangeId = change.Id, Complete = true });
        Assert.Equal(ChangeState.Merging, await State(rig, change.Id));
    }

    private static async Task<string> Started(Rig rig)
    {
        string change = await rig.Report();
        await rig.Send("developer", new SetMode { ChangeId = change, Mode = ChangeMode.Act });
        return change;
    }

    private static async Task Work(Rig rig, string change)
    {
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);
    }

    private static async Task Auto(Rig rig, string change, bool complete = false, bool merge = false)
        => await rig.Send("developer", new SetAuto { ChangeId = change, AutoComplete = complete, AutoMerge = merge });

    private static async Task<ChangeState> State(Rig rig, string change)
        => (await rig.Change(change)).Summary.State;
}
