namespace Markwardt.Portal.Dev.Tests;

/// <summary>When a mission picks, how many, and that none is made twice or lost.</summary>
public sealed class CyclePickTests
{
    private static int Asked(Rig rig, JobKind kind = JobKind.Pick)
        => rig.Runner.Jobs.Count(job => job.Kind == kind);

    private static async Task Wait(Rig rig, int minutes = 2)
    {
        rig.Time.Pass(TimeSpan.FromMinutes(minutes));
        await rig.Tick();
    }

    private static async Task Fail(Rig rig, RigJob job, WorkerEventKind kind = WorkerEventKind.Failed)
    {
        rig.Worker.Emit(job.JobId, kind, item => item with { Text = "It broke.", ResetsAt = kind == WorkerEventKind.LimitReached ? rig.Time.GetUtcNow().AddMinutes(30) : null });
        await rig.Pump();
    }

    [Fact]
    public async Task APickStartsStraightAwayAsTheMissionsOwn()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AutoComplete = true });

        ChangeSummary made = Assert.Single(await rig.Pick("Sort the list"));

        Assert.Equal(("Sort the list", ChangeState.Working, "Tidy", ""), (made.Title, made.State, made.Reporter.Name, made.Reporter.Id));
        Assert.Equal(("Tidy", true), (made.Mission!.Name, made.Mission.IsActive));
        RigJob planned = rig.Planned();
        Assert.Equal((RunnerJobKind.Chat, mission, ""), (planned.Handed.Kind, planned.CycleId, planned.ChangeId));
        RigJob work = rig.Job(made.Id);
        Assert.Contains("> Do Sort the list.", work.Prompt, StringComparison.Ordinal);
        Assert.Contains("mission", work.Prompt, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("[[person", work.Prompt, StringComparison.Ordinal);
        ChangeView view = await rig.Change(made.Id);
        Assert.Empty(view.Credits);
        Assert.True(view.AutoComplete);
        CycleView page = await rig.Mission(mission);
        Assert.Equal((made.Number, "Sort the list", CycleChangeStatus.Working), (page.Changes[0].Number, page.Changes[0].Title, page.Changes[0].Status));
        Assert.Equal((CycleState.Running, 1, 1), (page.Summary.State, page.Summary.Runs, page.Summary.Counts.Working));
    }

    [Fact]
    public async Task ItKeepsAtOnceWorkingAndPicksAsManyAsAreMissing()
    {
        await using Rig rig = await Rig.Create();
        await rig.AddCycle(rig.Cycle() with { AtOnce = 3 });

        IReadOnlyList<ChangeSummary> first = await rig.Pick("A", "B", "C", "D");
        Assert.Equal(["A", "B", "C"], first.Select(change => change.Title));
        await Wait(rig);
        Assert.Equal(1, Asked(rig));

        await rig.Complete(first[0].Id);
        await rig.Complete(first[1].Id);
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        IReadOnlyList<ChangeSummary> second = await rig.Pick("E", "F", "G");

        Assert.Contains("2 at most", rig.Planned().Prompt, StringComparison.Ordinal);
        Assert.Equal(["E", "F"], second.Select(change => change.Title));
    }

    [Fact]
    public async Task MaxUnmergedHoldsItBackUntilOneIsMerged()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AtOnce = 2, MaxUnmerged = 3 });
        IReadOnlyList<ChangeSummary> first = await rig.Pick("A", "B");
        await rig.Complete(first[0].Id);
        await rig.Complete(first[1].Id);
        rig.Time.Pass(TimeSpan.FromMinutes(2));

        ChangeSummary third = Assert.Single(await rig.Pick("C", "D"));
        await rig.Complete(third.Id);
        await Wait(rig);

        CycleSummary held = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Waiting, "3 of its changes are not merged", 3), (held.State, held.Why, held.Counts.Unmerged));
        Assert.Null(held.NextPick);
        Assert.Equal(2, Asked(rig));

        await rig.Send("developer", new CancelChange { ChangeId = third.Id, Reason = "Not now." });
        Assert.Equal(CycleState.Running, (await rig.Mission(mission)).Summary.State);
        Assert.Single(await rig.Pick("E", "F"));
        Assert.Contains("cancelled, because: Not now.", rig.Planned().Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItFinishesWithMaxChanges()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AtOnce = 5, MaxRuns = 2 });

        IReadOnlyList<ChangeSummary> made = await rig.Pick("A", "B", "C");
        await rig.Complete(made[0].Id);
        await rig.Complete(made[1].Id);
        await Wait(rig);

        Assert.Equal((2, 1), (made.Count, Asked(rig)));
        CycleSummary standing = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Finished, true), (standing.State, standing.IsCurrent));
        Assert.False((await rig.Change(made[0].Id)).Summary.Mission!.IsActive);
    }

    [Fact]
    public async Task TheIntervalRunsFromItsLastPick()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { IntervalMinutes = 60 });
        ChangeSummary first = Assert.Single(await rig.Pick("A"));
        await rig.Complete(first.Id);

        await Wait(rig, 30);
        Assert.Equal(1, Asked(rig));
        Assert.Equal(TimeSpan.FromMinutes(30), (await rig.Mission(mission)).Summary.NextPick - rig.Time.GetUtcNow());
        rig.Time.Pass(TimeSpan.FromMinutes(31));
        Assert.Single(await rig.Pick("B"));
    }

    [Fact]
    public async Task ARestartWhilePickingNeitherPicksTwiceNorLosesThePick()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Tick();
        RigJob asked = rig.Planned();

        await rig.Restart();
        await rig.Tick();
        Assert.Equal(1, Asked(rig));
        await rig.Complete(asked, rig.Picks("A"));
        await rig.Restart();
        await Wait(rig);

        Assert.Equal(1, Asked(rig));
        Assert.Equal(["A"], (await rig.Mission(mission)).Changes.Select(change => change.Title));
    }

    [Fact]
    public async Task APickWhoseJobIsGoneIsAskedForAgain()
    {
        await using Rig rig = await Rig.Create();
        await rig.AddCycle();
        await rig.Tick();
        string gone = rig.Planned().JobId;
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Jobs.Remove(gone));

        Assert.Single(await rig.Pick("A"));
        Assert.Equal(2, Asked(rig));
    }

    [Fact]
    public async Task AnUnreadableOrFailedPickIsTriedAgainLaterAndLaterAndSaysSo()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Tick();
        await rig.Complete(rig.Planned(), "I would sort the list.");

        CycleSummary waiting = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Waiting, "The planner's picks could not be read"), (waiting.State, waiting.Why));
        await rig.Tick();
        Assert.Equal(1, Asked(rig));
        await Wait(rig, 1);
        Assert.Equal(2, Asked(rig));
        await Fail(rig, rig.Planned());
        Assert.Equal("It broke.", (await rig.Mission(mission)).Summary.Why);
        Assert.Equal("Its planner failed and tries again", (await rig.Mission(mission, "reporter")).Summary.Why);
        await Wait(rig, 1);
        Assert.Equal(2, Asked(rig));
        await Wait(rig, 1);

        await rig.Complete(rig.Planned(), rig.Picks("A"));
        Assert.Equal((3, CycleState.Running), (Asked(rig), (await rig.Mission(mission)).Summary.State));
    }

    [Fact]
    public async Task ALimitIsWaitedForAndIsNoFailure()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Tick();
        await Fail(rig, rig.Planned(), WorkerEventKind.LimitReached);
        await rig.Tick();

        Assert.Equal(1, Asked(rig));
        Assert.Equal(CycleState.Waiting, (await rig.Mission(mission)).Summary.State);
        await Wait(rig, 31);
        Assert.Equal(2, Asked(rig));
    }

    [Fact]
    public async Task ItPausesWhenNothingIsWorthDoingAndSaysSo()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();

        Assert.Empty(await rig.Pick());
        CycleSummary paused = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Paused, "The planner found nothing worth doing"), (paused.State, paused.Why));
        await Wait(rig, 100);
        Assert.Equal(1, Asked(rig));

        await rig.Send("developer", new PauseCycle { ProductId = rig.ProductId, CycleId = mission, IsPaused = false });
        Assert.Single(await rig.Pick("A"));
    }

    [Fact]
    public async Task PausingGivesUpThePickUnderWayAndSaysWho()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        await rig.Tick();
        RigJob asked = rig.Planned();

        await rig.Send("manager", new PauseCycle { ProductId = rig.ProductId, CycleId = mission, IsPaused = true });
        await rig.Runner.Take();

        Assert.Contains(asked.JobId, rig.Runner.Cancels);
        Assert.Equal((CycleState.Paused, "manager paused it"), ((await rig.Mission(mission)).Summary.State, (await rig.Mission(mission)).Summary.Why));
        await Wait(rig, 100);
        Assert.Empty((await rig.Mission(mission)).Changes);
    }

    [Fact]
    public async Task RoomIsCountedAnewWhenTheAnswerComes()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AtOnce = 3 });
        await rig.Tick();
        RigJob asked = rig.Planned();
        await rig.Send("developer", new SaveCycle { Cycle = (await rig.Mission(mission)).Info with { AtOnce = 1 } });

        await rig.Complete(asked, rig.Picks("A", "B", "C"));

        Assert.Equal(["A"], (await rig.Mission(mission)).Changes.Select(change => change.Title));
    }

    [Fact]
    public async Task ItStopsAfterThreeFailuresInARowTellsHostsAndCountsAnewOnceResumed()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AtOnce = 2 });
        IReadOnlyList<ChangeSummary> first = await rig.Pick("A", "B");
        await rig.Fail(first[0].Id);
        await rig.Fail(first[1].Id);
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        IReadOnlyList<ChangeSummary> second = await rig.Pick("C", "D");
        await rig.Complete(second[0].Id);
        await rig.Fail(second[1].Id);
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        IReadOnlyList<ChangeSummary> third = await rig.Pick("E", "F");
        rig.Notices.Clear();
        await rig.Fail(third[0].Id);
        Assert.Equal(CycleState.Running, (await rig.Mission(mission)).Summary.State);
        await rig.Fail(third[1].Id);
        await Wait(rig);

        CycleSummary stopped = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Stopped, "3 of its changes failed and none was done in between", 5), (stopped.State, stopped.Why, stopped.Counts.Stuck));
        PortalNotice told = Assert.Single(rig.Notices.Of("owner"), notice => notice.Thing == $"cycle:{mission}");
        Assert.Equal($"_/missions/{mission}", told.Path);
        Assert.DoesNotContain(rig.Notices.Of("developer"), notice => notice.Thing == $"cycle:{mission}");
        Assert.Equal(3, Asked(rig));
        await Wait(rig, 100);
        Assert.Single(rig.Notices.Sent, sent => sent.UserId == "owner" && sent.Notice.Thing == $"cycle:{mission}");

        await rig.Send("developer", new PauseCycle { ProductId = rig.ProductId, CycleId = mission, IsPaused = false });
        Assert.Equal(CycleState.Running, (await rig.Mission(mission)).Summary.State);
        Assert.Empty(rig.Notices.Of("owner"));
        Assert.Equal(2, (await rig.Pick("G", "H")).Count);
    }

    [Fact]
    public async Task FailedMergesCountAsFailuresToo()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle(rig.Cycle() with { AtOnce = 3 });
        IReadOnlyList<ChangeSummary> made = await rig.Pick("A", "B", "C");
        foreach (ChangeSummary change in made)
        {
            await rig.Complete(change.Id);
        }

        foreach (ChangeSummary change in made)
        {
            Assert.NotEqual(CycleState.Stopped, (await rig.Mission(mission)).Summary.State);
            await rig.Send("developer", new SetComplete { ChangeId = change.Id, Complete = true });
            await rig.Send("developer", new MergeChange { ChangeId = change.Id });
            await rig.Fail(change.Id, JobKind.Merge);
        }

        CycleSummary stopped = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Stopped, 3), (stopped.State, stopped.Counts.Stuck));
    }

    [Fact]
    public async Task APauseByADeveloperIsStuckButNoFailure()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        for (int made = 0; made < 3; made++)
        {
            ChangeSummary change = Assert.Single(await rig.Pick($"Change {made}"));
            await rig.Send("developer", new PauseWork { ChangeId = change.Id, Mode = PauseMode.Hard });
            rig.Worker.Emit(rig.Job(change.Id).JobId, WorkerEventKind.Paused);
            await rig.Pump();
            rig.Time.Pass(TimeSpan.FromMinutes(2));
        }

        CycleSummary standing = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Running, 3), (standing.State, standing.Counts.Stuck));
    }

    [Fact]
    public async Task OnlySharedAgentsServeIt()
    {
        await using Rig rig = await Rig.Create();
        string own = await rig.AddAgent("Own", "owner", [[await rig.AddEngine("Own")]], false);
        string shared = await rig.AddAgent("Lent", "owner", [[await rig.AddEngine("Lent")]]);

        await Assert.ThrowsAsync<DevException>(() => rig.AddCycle(rig.Cycle() with { AgentIds = [[own]] }, user: "owner"));
        string mission = await rig.AddCycle(rig.Cycle() with { AgentIds = [[shared]] });
        await rig.Send("owner", new AddSuiteAgent { SuiteId = rig.SuiteId, AgentId = shared, IsShared = false });
        await rig.Send("owner", new AddSuiteAgent { SuiteId = rig.SuiteId, AgentId = rig.AgentId, IsShared = false });
        await rig.Tick();

        CycleSummary stopped = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Stopped, "It has no shared agent", 0), (stopped.State, stopped.Why, Asked(rig)));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new PauseCycle { ProductId = rig.ProductId, CycleId = mission, IsPaused = false }));
        await rig.Send("owner", new AddSuiteAgent { SuiteId = rig.SuiteId, AgentId = rig.AgentId, IsShared = true });
        Assert.Single(await rig.Pick("A"));
    }

    [Fact]
    public async Task ThePlannerIsToldOfItsPicksAndOfOtherOpenChangesButNotOfReports()
    {
        await using Rig rig = await Rig.Create();
        string open = await rig.Report(text: "An open matter");
        await rig.Send("developer", new SetTitle { ChangeId = open, Title = "An open matter" });
        string report = await rig.Reported(text: "A wish");
        await rig.Send("developer", new SetTitle { ChangeId = report, Title = "A wish" });
        string mission = await rig.AddCycle();
        ChangeSummary first = Assert.Single(await rig.Pick("Sort the list"));
        await rig.Complete(first.Id);
        await rig.Send("developer", new CancelChange { ChangeId = first.Id, Reason = "Too much." });
        await rig.Send("developer", new DeleteChange { ChangeId = first.Id });
        rig.Time.Pass(TimeSpan.FromMinutes(2));

        await rig.Tick();

        string prompt = rig.Planned().Prompt;
        Assert.Contains("An open matter", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("A wish", prompt, StringComparison.Ordinal);
        Assert.Contains($"- #{first.Number} Sort the list", prompt, StringComparison.Ordinal);
        Assert.Contains("cancelled, then deleted, because: Too much.", prompt, StringComparison.Ordinal);
        CycleChange kept = Assert.Single((await rig.Mission(mission)).Changes);
        Assert.Equal((CycleChangeStatus.Gone, "Sort the list", "Deleted: Too much.", null), (kept.Status, kept.Title, kept.Detail, kept.Change));
    }

    [Fact]
    public async Task APromptOfAMissionThatADeveloperRewritesIsTheirs()
    {
        await using Rig rig = await Rig.Create();
        await rig.AddCycle();
        string change = Assert.Single(await rig.Pick("A")).Id;
        await rig.Store.Run(() =>
        {
            ChangeData data = rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!;
            data.Queued.Add(new() { Id = "queued", Text = "Do more.", IsOfCycle = true, UserId = "" });
        });

        await rig.Send("developer", new SavePrompt { ChangeId = change, PromptId = "queued", Text = "Do less." });

        PromptData prompt = await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.Queued.Single());
        Assert.Equal(("Do less.", "developer", false), (prompt.Text, prompt.AuthorId, prompt.IsOfCycle));
    }

    [Fact]
    public async Task AReplicaKeepsThatAnAiWroteThePrompt()
    {
        await using Rig rig = await Rig.Create();
        await rig.AddCycle();
        string change = Assert.Single(await rig.Pick("A")).Id;
        await rig.Complete(change);
        string line = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;

        string copy = (await rig.Send("developer", new Replicate { ChangeId = change, LineId = line })).Id;
        string prepared = Assert.Single((await rig.Change(copy, "developer")).Prepared).Id;
        await rig.Send("developer", new SendPrompt { ChangeId = copy, PromptId = prepared });

        string prompt = rig.Job(copy).Prompt;
        Assert.Contains("written by an AI for no person", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("[[person:developer]], role Developer", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARestoredMissionWaitsForADeveloper()
    {
        await using Rig rig = await Rig.Create();
        string mission = await rig.AddCycle();
        string change = Assert.Single(await rig.Pick("A")).Id;
        rig.Time.Pass(TimeSpan.FromSeconds(10));
        string backup = await rig.BackUp();
        await rig.Complete(change);

        await rig.Admin(new RestoreSuiteBackup { SuiteId = rig.SuiteId, Backup = backup });
        await Wait(rig);

        CycleSummary held = (await rig.Mission(mission)).Summary;
        Assert.Equal((CycleState.Paused, "Restored from a backup", 1), (held.State, held.Why, Asked(rig)));
    }
}
