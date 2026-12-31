namespace Markwardt.Portal.Dev.Tests;

public sealed class DependencyTests
{
    // What the worker says each change lacks of its line.
    private static Dictionary<string, IReadOnlyList<string>> Lacking(Rig rig)
    {
        Dictionary<string, IReadOnlyList<string>> lacking = new();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, id => lacking.GetValueOrDefault(id) ?? []) };
        rig.Worker.Answers[typeof(MoveChange)] = request =>
        {
            // One moved to its line lacks nothing of it.
            lacking.Remove(((MoveChange)request).ChangeId);
            return new ChangeMoved { Moved = true };
        };
        return lacking;
    }

    private static async Task<string> Follow(Rig rig, string on, bool strict = true, bool start = true, bool auto = false)
        => (await rig.Send("developer", new AddChange
        {
            ProductId = rig.ProductId,
            LineId = rig.LineId,
            Prompt = "Build on it.",
            Start = start,
            AutoComplete = auto,
            AutoMerge = auto,
            Dependencies = [new() { ChangeId = on, Strict = strict }],
        })).Id;

    private static async Task Work(Rig rig, string change)
    {
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);
    }

    private static async Task Land(Rig rig, string change)
    {
        await Work(rig, change);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await rig.Send("developer", new MergeChange { ChangeId = change });
        await rig.Complete(change, JobKind.Merge);
    }

    private static bool Started(Rig rig, string change, JobKind kind = JobKind.Work)
        => rig.Runner.Jobs.Any(job => job.ChangeId == change && job.Kind == kind);

    [Fact]
    public async Task AStrictDependencyHoldsBackWorkUntilItIsMerged()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();

        string second = await Follow(rig, first);

        ChangeView held = await rig.Change(second);
        Assert.Equal(ChangeState.Open, held.Summary.State);
        Assert.True(held.Summary.IsHeld);
        Assert.Equal(["#1"], held.Summary.WaitsOn);
        Assert.Single(held.Queued);
        Assert.False(Started(rig, second));

        await Land(rig, first);

        ChangeView view = await rig.Change(second);
        Assert.Equal(ChangeState.Working, view.Summary.State);
        Assert.False(view.Summary.IsHeld);
        Assert.Empty(view.Summary.WaitsOn);
        Assert.True(Assert.Single(view.Dependencies).IsMet);
        Assert.Contains("merged, in your files", rig.Job(second).Instructions);
    }

    [Fact]
    public async Task AFollowUpNotStartedYetMovesForFreeBeforeItStarts()
    {
        await using Rig rig = await Rig.Create();
        Dictionary<string, IReadOnlyList<string>> lacking = Lacking(rig);
        string first = await rig.Report();
        string second = await Follow(rig, first);
        lacking[second] = [first];

        await Land(rig, first);

        Assert.Equal(second, Assert.Single(rig.Worker.Of<MoveChange>()).ChangeId);
        Assert.False(Started(rig, second, JobKind.Update));
        ChangeView view = await rig.Change(second);
        Assert.Equal(ChangeState.Working, view.Summary.State);
        Assert.Equal(0, view.Summary.Behind);
        Assert.Contains("merged, in your files", rig.Job(second).Instructions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChangeNotStartedIsNotMovedWhereNothingWaitsToRun(bool auto)
    {
        await using Rig rig = await Rig.Create();
        Dictionary<string, IReadOnlyList<string>> lacking = Lacking(rig);
        string first = await rig.Report();
        string second = await Follow(rig, first, start: false, auto: auto);
        lacking[second] = [first];

        await Land(rig, first);
        await rig.Tick();

        Assert.Empty(rig.Worker.Of<MoveChange>());
        ChangeView view = await rig.Change(second);
        Assert.Equal(ChangeState.Open, view.Summary.State);
        Assert.Equal(1, view.Summary.Behind);
        Assert.False(Assert.Single(view.Dependencies).IsMet);
    }

    [Fact]
    public async Task ALooseDependencyLetsWorkRunButNotCompleteOrMerge()
    {
        await using Rig rig = await Rig.Create();
        Dictionary<string, IReadOnlyList<string>> lacking = Lacking(rig);
        string first = await rig.Report();
        string second = await Follow(rig, first, strict: false, auto: true);
        await rig.Complete(second);

        ChangeView waiting = await rig.Change(second);
        Assert.Equal(ChangeState.Ready, waiting.Summary.State);
        Assert.False(waiting.Summary.IsHeld);
        DevException refused = await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SetComplete { ChangeId = second, Complete = true }));
        Assert.Contains("#1", refused.Message);
        await rig.Tick();
        Assert.False(Started(rig, second, JobKind.Update));

        lacking[second] = [first];
        await Land(rig, first);

        Assert.True((await rig.Change(second)).Summary.IsUpdating);
        Assert.Contains("merged, in your files", rig.Job(second, JobKind.Update).Instructions);
        lacking[second] = [];
        await rig.Complete(second, JobKind.Update);

        ChangeView view = await rig.Change(second);
        Assert.Equal(ChangeState.Merging, view.Summary.State);
    }

    [Fact]
    public async Task AHeldChangeThatWasWorkedOnIsUpdatedBeforeWhatWasSentRuns()
    {
        await using Rig rig = await Rig.Create();
        Dictionary<string, IReadOnlyList<string>> lacking = Lacking(rig);
        string first = await rig.Report();
        string second = await rig.Report();
        await Work(rig, second);
        await rig.Send("developer", new SetDependency { ChangeId = second, OnChangeId = first, Strict = true });
        await rig.Send("developer", new SendPrompt { ChangeId = second, Text = "Now use it." });
        Assert.Single((await rig.Change(second)).Queued);

        lacking[second] = [first];
        await Land(rig, first);

        Assert.True((await rig.Change(second)).Summary.IsUpdating);
        lacking[second] = [];
        await rig.Complete(second, JobKind.Update);

        Assert.Equal(Rig.Framed("Now use it."), rig.Job(second).Prompt);
        Assert.Equal(ChangeState.Working, (await rig.Change(second)).Summary.State);
    }

    [Fact]
    public async Task AFailedUpdateIsNotStartedByItselfAgainUntilMoreIsMerged()
    {
        await using Rig rig = await Rig.Create();
        Dictionary<string, IReadOnlyList<string>> lacking = Lacking(rig);
        string first = await rig.Report();
        string second = await Follow(rig, first, strict: false, auto: true);
        await rig.Complete(second);
        lacking[second] = [first];
        await Land(rig, first);
        rig.Worker.Emit(rig.Job(second, JobKind.Update).JobId, WorkerEventKind.Failed, item => item with { Text = "No." });
        await rig.Pump();

        await rig.Tick();
        await rig.Tick();

        Assert.Single(rig.Runner.Jobs, job => job.ChangeId == second && job.Kind == JobKind.Update);
        ChangeView view = await rig.Change(second);
        Assert.Equal("No.", view.UpdateFailure);
        Assert.False(Assert.Single(view.Dependencies).IsMet);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new SetComplete { ChangeId = second, Complete = true }));
    }

    [Fact]
    public async Task APipelineRunsItselfOneChangeAfterAnother()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await Follow(rig, first, auto: true);
        string third = await Follow(rig, second, auto: true);

        ChangeView view = await rig.Change(first);
        Assert.Equal([(second, 0), (third, 1)], view.FollowUps.Select(item => (item.Link.ChangeId, item.Depth)));
        await Land(rig, first);
        Assert.False(Started(rig, third));
        await rig.Complete(second);
        await rig.Complete(second, JobKind.Merge);

        Assert.Equal(ChangeState.Merged, (await rig.Change(second)).Summary.State);
        Assert.Equal(ChangeState.Working, (await rig.Change(third)).Summary.State);
    }

    [Fact]
    public async Task RemovingADependencyLetsWhatWasSentRun()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await Follow(rig, first);

        await rig.Send("developer", new RemoveDependency { ChangeId = second, OnChangeId = first });

        Assert.Equal(Rig.Framed("Build on it."), rig.Job(second).Prompt);
        Assert.Empty((await rig.Change(second)).Dependencies);
    }

    [Fact]
    public async Task MakingADependencyLooseLetsWhatWasSentRun()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await Follow(rig, first);

        await rig.Send("developer", new SetDependency { ChangeId = second, OnChangeId = first, Strict = false });

        Assert.Equal(ChangeState.Working, (await rig.Change(second)).Summary.State);
    }

    [Fact]
    public async Task ACompleteChangeGivenSomethingToWaitForIsNoLongerComplete()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await rig.Report();
        await Work(rig, second);
        await rig.Send("developer", new SetComplete { ChangeId = second, Complete = true });

        await rig.Send("developer", new SetDependency { ChangeId = second, OnChangeId = first });

        Assert.Equal(ChangeState.Ready, (await rig.Change(second)).Summary.State);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new MergeChange { ChangeId = second }));
    }

    [Fact]
    public async Task PausedWorkIsNotResumedWhileHeld()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = second, Text = "Fix it." });
        rig.Worker.Emit(rig.Job(second).JobId, WorkerEventKind.Started);
        await rig.Pump();
        await rig.Send("developer", new PauseWork { ChangeId = second, Mode = PauseMode.Hard });
        rig.Worker.Emit(rig.Job(second).JobId, WorkerEventKind.Paused);
        await rig.Pump();
        await rig.Send("developer", new SetDependency { ChangeId = second, OnChangeId = first, Strict = true });
        await rig.Send("developer", new SetAutoResume { ChangeId = second, AfterMinutes = 0 });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new ResumeWork { ChangeId = second }));
        await rig.Tick();

        Assert.Equal(ChangeState.Paused, (await rig.Change(second)).Summary.State);
    }

    [Fact]
    public async Task ALoopWaitsWhileHeld()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await rig.Report();
        await rig.Send("developer", new SetDependency { ChangeId = second, OnChangeId = first, Strict = true });

        await rig.Send("developer", new StartLoop { ChangeId = second, Text = "Again.", MaxRuns = 2 });
        await rig.Tick();

        Assert.False(Started(rig, second));
        Assert.Equal(0, (await rig.Change(second)).Loop!.Runs);
        await Land(rig, first);
        await rig.Tick();
        Assert.Equal(Rig.Framed("Again."), rig.Job(second).Prompt);
    }

    [Fact]
    public async Task DependenciesThatCannotBeMetAreRefused()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await Follow(rig, first, start: false);
        string third = await Follow(rig, second, start: false);
        string cancelled = await rig.Report();
        await rig.Send("developer", new CancelChange { ChangeId = cancelled });
        string other = (await rig.Send("owner", new CreateLine { ProductId = rig.ProductId })).Id;
        string apart = (await rig.Send("developer", new AddChange { ProductId = rig.ProductId, LineId = other, Discussion = "Elsewhere." })).Id;

        Task Depend(string change, string on, string user = "developer")
            => rig.Send(user, new SetDependency { ChangeId = change, OnChangeId = on });

        await Assert.ThrowsAsync<DevException>(() => Depend(first, first));
        await Assert.ThrowsAsync<DevException>(() => Depend(first, third));
        await Assert.ThrowsAsync<DevException>(() => Depend(first, cancelled));
        await Assert.ThrowsAsync<DevException>(() => Depend(first, apart));
        await Assert.ThrowsAsync<DevException>(() => Depend(third, first, "reporter"));
        await Assert.ThrowsAsync<DevException>(() => Follow(rig, apart));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new DeleteChange { ChangeId = first }));
    }

    [Fact]
    public async Task ACancelledDependencyKeepsTheOtherWaitingUntilItIsRemovedAndMayThenBeDeleted()
    {
        await using Rig rig = await Rig.Create();
        string first = await rig.Report();
        string second = await Follow(rig, first);

        await rig.Send("developer", new CancelChange { ChangeId = first });
        await rig.Tick();

        ChangeView view = await rig.Change(second);
        Assert.True(view.Summary.IsHeld);
        Assert.Equal(ChangeState.Cancelled, Assert.Single(view.Dependencies).State);
        await rig.Send("developer", new CancelChange { ChangeId = second });
        await rig.Send("developer", new DeleteChange { ChangeId = first });
        Assert.Empty((await rig.Change(second)).Dependencies);
    }
}
