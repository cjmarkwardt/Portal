namespace Markwardt.Portal.Dev.Tests;

public sealed class UpdateTests
{
    // A change that is ready, with another merged into its line since.
    private static async Task<string> Behind(Rig rig, int count = 1)
    {
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)[.. Enumerable.Range(0, count).Select(index => $"other{index}")]) };
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);
        await rig.Merged();

        // The count is now as the worker says it is after an update.
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)[]) };
        return change;
    }

    [Fact]
    public async Task AMergeHasTheOtherChangesOfTheLineCountedAgain()
    {
        await using Rig rig = await Rig.Create();

        string change = await Behind(rig, 3);

        Assert.Equal(3, (await rig.Change(change)).Summary.Behind);
        CountBehind asked = rig.Worker.Of<CountBehind>()[^1];
        Assert.Equal(rig.LineId, asked.LineId);
        Assert.Equal([change], asked.ChangeIds);
    }

    [Fact]
    public async Task AChangeRecordsItsCommitWhenItsLineIsKnownAndAgainWhenTheLineIsChosenAnew()
    {
        await using Rig rig = await Rig.Create();
        string other = (await rig.Send("manager", new CreateLine { ProductId = rig.ProductId, Major = 0 })).Id;

        string change = await rig.Report();
        string later = (await rig.Send("developer", new AddChange { ProductId = rig.ProductId, Discussion = "Somewhere." })).Id;

        PinChange first = Assert.Single(rig.Worker.Of<PinChange>());
        Assert.Equal((change, rig.LineId, false), (first.ChangeId, first.LineId, first.Moves));

        await rig.Send("developer", new SetLine { ChangeId = later, LineId = rig.LineId });
        await rig.Send("developer", new SetLine { ChangeId = later, LineId = rig.LineId });
        await rig.Send("developer", new SetLine { ChangeId = later, LineId = other });

        Assert.Equal([(rig.LineId, false), (other, true)], rig.Worker.Of<PinChange>().Where(pin => pin.ChangeId == later).Select(pin => (pin.LineId, pin.Moves)));

        await rig.Send("owner", new DeleteChange { ChangeId = change });

        Assert.Contains(rig.Worker.Of<DeleteCopy>(), deleted => deleted.ChangeId == change);
    }

    [Fact]
    public async Task AChangeFromBeforeCommitsWereRecordedGetsOneAtATick()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.IsPinned = false);

        await rig.Tick();
        await rig.Tick();

        Assert.Equal([false, false], rig.Worker.Of<PinChange>().Select(pin => pin.Moves));
    }

    [Fact]
    public async Task AChangeNotStartedCountsAsBehindAndUpdatesAtOnceWithNoEngine()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)["other"]) };
        string change = await rig.Report();
        await rig.Merged();
        rig.Worker.Answers[typeof(CountBehind)] = _ => new BehindCounts();
        await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Data.Engines.Clear());
        Assert.Equal(1, (await rig.Change(change)).Summary.Behind);

        await rig.Send("developer", new UpdateChange { ChangeId = change });

        MoveChange move = Assert.Single(rig.Worker.Of<MoveChange>());
        Assert.Equal((change, rig.LineId), (move.ChangeId, move.LineId));
        ChangeView view = await rig.Change(change);
        Assert.Equal((ChangeState.Open, 0), (view.Summary.State, view.Summary.Behind));
        Assert.Null(view.UpdateFailure);
        Assert.DoesNotContain(rig.Runner.Jobs, job => job.ChangeId == change && job.Kind != JobKind.Title);
    }

    [Fact]
    public async Task ACompleteChangeThatAlteredNothingStaysCompleteThroughAFreeUpdate()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)["other"]) };
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Look only." });
        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Completed, item => item with { Text = "Nothing to alter." });
        await rig.Pump();
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Merged();
        rig.Worker.Answers[typeof(CountBehind)] = _ => new BehindCounts();

        await rig.Send("developer", new UpdateChange { ChangeId = change });

        ChangeView view = await rig.Change(change);
        Assert.Equal((ChangeState.Complete, 0), (view.Summary.State, view.Summary.Behind));
        Assert.False(view.Summary.IsUpdating);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Now alter." });
        Assert.Contains("an update from the line", rig.Job(change).Instructions);
    }

    [Fact]
    public async Task AFreeUpdateTheWorkerCannotMakeSaysWhy()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)["other"]) };
        string change = await rig.Report();
        await rig.Merged();
        rig.Worker.Answers[typeof(MoveChange)] = _ => throw new DevException("The worker is away.");

        await rig.Send("developer", new UpdateChange { ChangeId = change });

        ChangeView view = await rig.Change(change);
        Assert.Equal((ChangeState.Open, 1), (view.Summary.State, view.Summary.Behind));
        Assert.Equal("The worker is away.", view.UpdateFailure);
    }

    [Fact]
    public async Task AnUpdateRunsOnTheChangesEngineAndLeavesTheChangeAsItWas()
    {
        await using Rig rig = await Rig.Create();
        string change = await Behind(rig);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });

        await rig.Send("developer", new UpdateChange { ChangeId = change });

        ChangeView updating = await rig.Change(change);
        Assert.Equal(ChangeState.Working, updating.Summary.State);
        Assert.True(updating.Summary.IsUpdating);
        RigJob job = rig.Job(change, JobKind.Update);
        Assert.Equal(change, job.Handed.SessionKey);
        Assert.Equal(rig.Job(change).Engine.EngineId, job.Engine.EngineId);

        await rig.Complete(change, JobKind.Update, "Resolved.");

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Complete, view.Summary.State);
        Assert.False(view.Summary.IsUpdating);
        Assert.Equal(0, view.Summary.Behind);
        Assert.Contains(view.Thread, entry => entry.Kind == ThreadEntryKind.Summary && entry.Text == "Resolved.");
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new UpdateChange { ChangeId = change }));
    }

    [Fact]
    public async Task AFailedUpdateSaysWhyAndKeepsTheStateAndTheCount()
    {
        await using Rig rig = await Rig.Create();
        string change = await Behind(rig, 2);
        await rig.Send("developer", new UpdateChange { ChangeId = change });

        rig.Worker.Emit(rig.Job(change, JobKind.Update).JobId, WorkerEventKind.Failed, item => item with { Text = "They cannot be reconciled." });
        await rig.Pump();

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Ready, view.Summary.State);
        Assert.Equal(2, view.Summary.Behind);
        Assert.Equal("They cannot be reconciled.", view.UpdateFailure);

        await rig.Send("developer", new UpdateChange { ChangeId = change });

        Assert.Null((await rig.Change(change)).UpdateFailure);
    }

    [Fact]
    public async Task AStoppedUpdateOfAPausedChangeLeavesItPaused()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)["other"]) };
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Started);
        await rig.Pump();
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Hard });
        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Paused);
        await rig.Pump();
        await rig.Merged();

        // The paused work left edits in its copy, which only the worker knows of.
        rig.Worker.Answers[typeof(MoveChange)] = _ => new ChangeMoved();
        await rig.Send("developer", new UpdateChange { ChangeId = change });
        string job = rig.Job(change, JobKind.Update).JobId;
        rig.Worker.Emit(job, WorkerEventKind.Started);
        await rig.Pump();
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Soft });
        Assert.True(Assert.Single(rig.Runner.Pauses, item => item.JobId == job).Hard);
        rig.Worker.Emit(job, WorkerEventKind.Paused);
        await rig.Pump();

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Paused, view.Summary.State);
        Assert.NotNull(view.Pause);
        await rig.Send("developer", new ResumeWork { ChangeId = change });
        Assert.True(rig.Job(change).Continue);
        Assert.Contains("an update from the line", rig.Job(change).Instructions);
    }

    [Fact]
    public async Task APromptSentWhileAChangeUpdatesRunsAfterIt()
    {
        await using Rig rig = await Rig.Create();
        string change = await Behind(rig);
        await rig.Send("developer", new UpdateChange { ChangeId = change });

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "And this." });
        Assert.Single((await rig.Change(change)).Queued);
        await rig.Complete(change, JobKind.Update);

        Assert.Equal(Rig.Framed("And this."), rig.Job(change).Prompt);
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task UpdatingAChangeWhoseMergeFailedCompletesItAndAutoMergeGoesOn()
    {
        await using Rig rig = await Rig.Create();
        string change = await Behind(rig);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Send("developer", new SetMode { ChangeId = change, Mode = ChangeMode.Act });
        await rig.Send("developer", new SetAuto { ChangeId = change, AutoComplete = false, AutoMerge = true });
        rig.Worker.Emit(rig.Job(change, JobKind.Merge).JobId, WorkerEventKind.Failed, item => item with { Text = "Broke." });
        await rig.Pump();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)["other"]) };
        await rig.Merged();

        await rig.Send("developer", new UpdateChange { ChangeId = change });
        await rig.Complete(change, JobKind.Update);

        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Merging, view.Summary.State);
        Assert.Null(view.FailureReason);
    }

    [Fact]
    public async Task OnlyThoseWhoRunAiWorkUpdateAndOnlyWhileNothingRuns()
    {
        await using Rig rig = await Rig.Create();
        string change = await Behind(rig);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new UpdateChange { ChangeId = change }));
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "More." });
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new UpdateChange { ChangeId = change }));
    }
}
