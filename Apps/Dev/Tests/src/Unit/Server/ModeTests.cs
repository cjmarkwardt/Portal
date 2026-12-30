namespace Markwardt.Portal.Dev.Tests;

public sealed class ModeTests
{
    private static ReportChange Report(Rig rig)
        => new() { ProductId = rig.ProductId, LineId = rig.LineId, Prompt = "Sort it." };

    private static Task<IdResult> Reported(Rig rig, ReportChange report)
        => rig.Send("developer", report);

    private static Task<Done> Switch(Rig rig, string change, ChangeMode mode, string user = "developer")
        => rig.Send(user, new SetMode { ChangeId = change, Mode = mode });

    [Theory]
    [InlineData(false, null, ChangeMode.Plan)]
    [InlineData(true, null, ChangeMode.Act)]
    [InlineData(true, ChangeMode.Plan, ChangeMode.Plan)]
    [InlineData(false, ChangeMode.Act, ChangeMode.Act)]
    public async Task AReportIsInPlanUnlessItStartsAtOnceOrAModeIsChosen(bool start, ChangeMode? chosen, ChangeMode expected)
    {
        await using Rig rig = await Rig.Create();

        string change = (await Reported(rig, Report(rig) with { Start = start, Mode = chosen })).Id;

        Assert.Equal(expected, (await rig.Change(change)).Summary.Mode);
    }

    [Fact]
    public async Task AReporterReportsInPlanButNeitherChoosesNorSwitchesTheMode()
    {
        await using Rig rig = await Rig.Create();
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", Report(rig) with { Mode = ChangeMode.Act }));

        string change = (await rig.Send("reporter", Report(rig))).Id;

        await Assert.ThrowsAsync<DevException>(() => Switch(rig, change, ChangeMode.Act, "reporter"));
        Assert.False((await rig.Change(change, "reporter")).CanSetMode);
        Assert.Equal(ChangeMode.Plan, (await rig.Change(change)).Summary.Mode);
    }

    [Fact]
    public async Task TheAiIsToldTheModeWithEveryPrompt()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Think." });
        Assert.Contains("Plan mode", rig.Job(change).Instructions, StringComparison.Ordinal);
        Assert.Contains("`Plans/`", rig.Job(change).Instructions, StringComparison.Ordinal);
        await rig.Complete(change);

        await Switch(rig, change, ChangeMode.Act);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Do it." });

        Assert.Contains("Act mode", rig.Job(change).Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("Plan mode", rig.Job(change).Instructions, StringComparison.Ordinal);
        Assert.Equal("Do it.", rig.Job(change).Prompt);
    }

    [Fact]
    public async Task SwitchingWhileItWorksTellsTheWorkAtOnceAndTheThreadNotesIt()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Think." });
        RigJob job = rig.Job(change);
        rig.Worker.Emit(job.JobId, WorkerEventKind.Started);
        await rig.Pump();

        await Switch(rig, change, ChangeMode.Act);

        RunnerJob told = Assert.Single(rig.Runner.Sent);
        Assert.Equal(job.JobId, told.TargetJobId);
        Assert.Contains("Act mode", told.Prompt, StringComparison.Ordinal);
        ChangeView view = await rig.Change(change);
        Assert.Contains(view.Thread, entry => entry.Kind == ThreadEntryKind.Note && entry.Text.EndsWith("switched it to Act mode.", StringComparison.Ordinal));
        Assert.Equal((ChangeState.Working, job.JobId), (view.Summary.State, rig.Job(change).JobId));
    }

    [Fact]
    public async Task SwitchingStartsNoWork()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Think." });
        await rig.Send("developer", new SetAuto { ChangeId = change, AutoComplete = true, AutoMerge = true });
        await rig.Complete(change);
        int jobs = rig.Runner.Jobs.Count;

        await Switch(rig, change, ChangeMode.Act);
        await rig.Tick();

        Assert.Equal(jobs, rig.Runner.Jobs.Count);
        Assert.Equal(ChangeState.Ready, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task AChangeInPlanNeitherCompletesNorMergesByItself()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SetAuto { ChangeId = change, AutoComplete = true, AutoMerge = true });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Think." });
        await rig.Complete(change);
        Assert.Equal(ChangeState.Ready, (await rig.Change(change)).Summary.State);

        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Tick();
        Assert.Equal(ChangeState.Complete, (await rig.Change(change)).Summary.State);

        await rig.Send("developer", new MergeChange { ChangeId = change });
        Assert.Equal(ChangeState.Merging, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task ACyclesChangesStartInAct()
    {
        await using Rig rig = await Rig.Create();
        await rig.Send("developer", new SaveCycle { Cycle = new() { Id = "", ProductId = rig.ProductId, LineId = rig.LineId, Name = "Tidy", Text = "Tidy up.", IntervalMinutes = 1 } });

        await rig.Tick();

        Assert.Equal(ChangeMode.Act, Assert.Single((await rig.Send("owner", new ListChanges { SuiteId = rig.SuiteId })).Changes).Mode);
    }

    [Fact]
    public async Task AChangeSavedWithoutAModeIsInAct()
    {
        await using Rig rig = await Rig.Create();

        Assert.Equal(ChangeMode.Act, new ChangeData { Id = "old" }.Mode);
    }
}
