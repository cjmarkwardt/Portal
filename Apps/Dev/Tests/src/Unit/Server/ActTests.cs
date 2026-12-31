namespace Markwardt.Portal.Dev.Tests;

/// <summary>Sending a prompt that switches a change from planning to acting and has the plan implemented.</summary>
public sealed class ActTests
{
    [Fact]
    public async Task ActSwitchesTheChangeAndHasThePlanImplementedWithWhatWasWritten()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Discussed();
        await rig.Send("developer", new SetMode { ChangeId = change, Mode = ChangeMode.Plan });

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Start with the parser.", Act = true });
        await rig.Tick();

        Assert.Equal(ChangeMode.Act, (await rig.Change(change, "developer")).Summary.Mode);
        Assert.Contains(Rig.Framed("Fully implement the plan.\n\nStart with the parser."), rig.Job(change).Prompt);
    }

    [Fact]
    public async Task ActNeedsNothingWritten()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Discussed();
        await rig.Send("developer", new SetMode { ChangeId = change, Mode = ChangeMode.Plan });

        await rig.Send("developer", new SendPrompt { ChangeId = change, Act = true });
        await rig.Tick();

        Assert.Contains(Rig.Framed("Fully implement the plan."), rig.Job(change).Prompt);
    }

    [Fact]
    public async Task ActIsRefusedToThoseWhoMayNotPrompt()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Discussed();
        await rig.Send("developer", new SetMode { ChangeId = change, Mode = ChangeMode.Plan });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new SendPrompt { ChangeId = change, Act = true }));

        Assert.Equal(ChangeMode.Plan, (await rig.Change(change, "developer")).Summary.Mode);
    }
}
