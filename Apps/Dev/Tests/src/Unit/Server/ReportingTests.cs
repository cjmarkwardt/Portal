namespace Markwardt.Portal.Dev.Tests;

/// <summary>How often a change's AI reports, and whether it first says what it understood.</summary>
public sealed class ReportingTests
{
    private static (int Minutes, bool Confirms) Shown(ChangeView view)
        => (view.StatusMinutes, view.ConfirmsPrompts);

    private static (int Minutes, bool Confirms) Given(RigJob job)
        => (job.Handed.StatusMinutes, job.Handed.ConfirmsPrompts);

    // Work on a change, as far as having been handed to the runner.
    private static async Task<RigJob> Work(Rig rig, string change)
    {
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        return rig.Job(change);
    }

    [Fact]
    public async Task AChangeReportsEveryTenMinutesAndConfirmsUnlessSet()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        RigJob job = await Work(rig, change);

        Assert.Equal((10, true), Shown(await rig.Change(change)));
        Assert.Equal((10, true), Given(job));
        Assert.DoesNotContain("minutes", job.Instructions);
    }

    [Fact]
    public async Task BothAreSetWhenAChangeIsCreated()
    {
        await using Rig rig = await Rig.Create();
        string change = (await rig.Send("developer", new AddChange { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Fix it.", StatusMinutes = 0, ConfirmsPrompts = false })).Id;

        Assert.Equal((0, false), Shown(await rig.Change(change)));
        Assert.Equal((0, false), Given(await Work(rig, change)));
    }

    [Fact]
    public async Task AlteringBothAppliesToTheNextWork()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        RigJob first = await Work(rig, change);

        await rig.Send("developer", new SetReporting { ChangeId = change, StatusMinutes = 45, ConfirmsPrompts = false });
        await rig.Complete(change);
        RigJob second = await Work(rig, change);

        Assert.NotEqual(first.JobId, second.JobId);
        Assert.Equal(((10, true), (45, false)), (Given(first), Given(second)));
        await rig.Restart();
        Assert.Equal((45, false), Shown(await rig.Change(change)));
    }

    [Fact]
    public async Task SettingOneLeavesTheOtherAsItIs()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await rig.Send("developer", new SetReporting { ChangeId = change, StatusMinutes = 45 });
        await rig.Send("developer", new SetReporting { ChangeId = change, ConfirmsPrompts = false });

        Assert.Equal((45, false), Shown(await rig.Change(change)));
    }

    [Fact]
    public async Task AReplicaReportsAsItsOriginalDoes()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SetReporting { ChangeId = change, StatusMinutes = 45, ConfirmsPrompts = false });
        string line = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;

        string copy = (await rig.Send("developer", new Replicate { ChangeId = change, LineId = line })).Id;

        Assert.Equal((45, false), Shown(await rig.Change(copy)));
    }

    [Theory]
    [InlineData("outsider", 10)]
    [InlineData("reporter", 10)]
    [InlineData("developer", -1)]
    [InlineData("developer", 1441)]
    public async Task OnlyDevelopersSetAnIntervalThatCanBe(string user, int minutes)
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.Send(user, new SetReporting { ChangeId = change, StatusMinutes = minutes, ConfirmsPrompts = false }));

        Assert.Equal((10, true), Shown(await rig.Change(change)));
    }

    [Fact]
    public async Task NothingIsSetOnAReportOrOnWhatIsMerged()
    {
        await using Rig rig = await Rig.Create();
        string reported = await rig.Reported();
        string merged = await rig.Merged();

        foreach (string change in (string[])[reported, merged])
        {
            await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SetReporting { ChangeId = change, StatusMinutes = 5, ConfirmsPrompts = true }));
        }
    }

    [Theory]
    [InlineData(5, 10)]
    [InlineData(0, 10)]
    [InlineData(30, 30)]
    public async Task AChangeFromBeforeKeepsTheIntervalSomeoneChoseForItsSuite(int suite, int expected)
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Store.Run(() =>
        {
            SuiteState state = rig.Store.Suite(rig.SuiteId)!;
            state.Data.StatusMinutes = suite;
            state.Changes.Find(change)!.StatusMinutes = null;
        });

        Assert.Equal((expected, true), Shown(await rig.Change(change)));
        Assert.Equal((expected, true), Given(await Work(rig, change)));
    }

    [Fact]
    public async Task AnUpdateAndAMergeReportAsTheChangeDoesAndConfirmNothing()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SetReporting { ChangeId = change, StatusMinutes = 25, ConfirmsPrompts = true });
        await Work(rig, change);
        await rig.Complete(change);
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)["other"]) };
        await rig.Merged();

        await rig.Send("developer", new UpdateChange { ChangeId = change });
        rig.Worker.Answers.Remove(typeof(CountBehind));
        await rig.Complete(change, JobKind.Update);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = change });

        Assert.Equal((25, false), Given(rig.Job(change, JobKind.Update)));
        Assert.Equal((25, false), Given(rig.Job(change, JobKind.Merge)));
    }

    [Fact]
    public async Task TheFixOfAReleaseReportsEveryTenMinutesAndConfirmsNothing()
    {
        await using Rig rig = await Rig.Create();
        await rig.Merged();
        await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "Notes" });

        await rig.Ran(false);
        await rig.Pump();

        Assert.Equal((10, false), Given(rig.Runner.Jobs.Last(job => job.Kind == JobKind.Fix)));
    }

    [Theory]
    [InlineData(null, null, 20, false)]
    [InlineData(0, true, 0, true)]
    public async Task AChangeOfACycleTakesWhatTheCycleSaysAndIsThenItsOwn(int? minutes, bool? confirms, int expectedMinutes, bool expectedConfirms)
    {
        await using Rig rig = await Rig.Create();
        CycleInfo cycle = rig.Cycle();
        string mission = await rig.AddCycle(cycle with { StatusMinutes = minutes ?? cycle.StatusMinutes, ConfirmsPrompts = confirms ?? cycle.ConfirmsPrompts });

        string change = Assert.Single(await rig.Pick("Tidy up")).Id;

        CycleInfo kept = (await rig.Mission(mission)).Info;
        Assert.Equal((expectedMinutes, expectedConfirms), (kept.StatusMinutes, kept.ConfirmsPrompts));
        Assert.Equal((expectedMinutes, expectedConfirms), Shown(await rig.Change(change)));
        Assert.Equal((expectedMinutes, expectedConfirms), Given(rig.Job(change)));
        await rig.Send("developer", new SetReporting { ChangeId = change, StatusMinutes = 3, ConfirmsPrompts = !expectedConfirms });
        Assert.Equal((3, !expectedConfirms), Shown(await rig.Change(change)));
    }

    [Fact]
    public async Task ACycleWithAnIntervalThatCannotBeIsRefused()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.AddCycle(rig.Cycle() with { StatusMinutes = -1 }));
    }

    [Fact]
    public async Task AStatusIsShownAndEndsNothing()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        RigJob job = await Work(rig, change);

        rig.Worker.Emit(job.JobId, WorkerEventKind.Started);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Status, item => item with { Text = "You want the button blue." });
        await rig.Pump();

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Working, view.Summary.State);
        Assert.Contains(view.Thread, entry => entry.Kind == ThreadEntryKind.Status && entry.Text == "You want the button blue.");
        Assert.DoesNotContain(view.Thread, entry => entry.Kind == ThreadEntryKind.Summary);
    }
}
