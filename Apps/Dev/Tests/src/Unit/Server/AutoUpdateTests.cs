namespace Markwardt.Portal.Dev.Tests;

/// <summary>Changes that keep themselves up to date with their line, acting for nobody.</summary>
public sealed class AutoUpdateTests
{
    private static readonly int day = 24 * 60;

    private static void LineIs(Rig rig, params string[] missing)
        => rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)missing) };

    // As the count comes when a line has moved.
    private static async Task FallBehind(Rig rig, string change, string other = "other")
        => await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.Missing = [other]);

    // A change that is ready, with edits of its own.
    private static async Task<string> Worked(Rig rig)
    {
        LineIs(rig);
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);
        return change;
    }

    private static Task Set(Rig rig, string change, int? minutes, string user = "developer")
        => rig.Send(user, new SetAutoUpdate { ChangeId = change, Minutes = minutes });

    private static int Updates(Rig rig, string change)
        => rig.Runner.Jobs.Count(job => job.ChangeId == change && job.Kind == JobKind.Update);

    [Fact]
    public async Task ItIsOffUnlessTurnedOnAsItIsAddedOrLater()
    {
        await using Rig rig = await Rig.Create();
        string plain = await rig.Report();
        string kept = (await rig.Send("developer", new AddChange { ProductId = rig.ProductId, LineId = rig.LineId, Discussion = "Keep it.", AutoUpdateMinutes = 60 })).Id;

        Assert.Null((await rig.Change(plain)).AutoUpdateMinutes);
        Assert.Equal(60, (await rig.Change(kept)).AutoUpdateMinutes);

        await Set(rig, plain, 0);
        await Set(rig, kept, null);

        Assert.Equal(0, (await rig.Change(plain)).AutoUpdateMinutes);
        Assert.Null((await rig.Change(kept)).AutoUpdateMinutes);
        await Assert.ThrowsAsync<DevException>(() => Set(rig, plain, -1));
        await Assert.ThrowsAsync<DevException>(() => Set(rig, plain, 0, "reporter"));
    }

    [Fact]
    public async Task ItChecksWhenTurnedOnAndThenAfterEachDelayOverAndOver()
    {
        await using Rig rig = await Rig.Create();
        LineIs(rig);
        string change = await rig.Report();
        await rig.Tick();
        await Set(rig, change, day);

        await FallBehind(rig, change);
        rig.Time.Pass(TimeSpan.FromHours(23));
        await rig.Tick();
        Assert.Empty(rig.Worker.Of<MoveChange>());

        rig.Time.Pass(TimeSpan.FromHours(1));
        await rig.Tick();
        Assert.Single(rig.Worker.Of<MoveChange>());
        Assert.Equal(0, (await rig.Change(change)).Summary.Behind);

        // Up to date at the next check, it waits out another delay.
        rig.Time.Pass(TimeSpan.FromDays(1));
        await rig.Tick();
        await FallBehind(rig, change, "later");
        rig.Time.Pass(TimeSpan.FromHours(12));
        await rig.Tick();
        Assert.Single(rig.Worker.Of<MoveChange>());

        rig.Time.Pass(TimeSpan.FromHours(12));
        await rig.Tick();
        Assert.Equal(2, rig.Worker.Of<MoveChange>().Count);
    }

    [Fact]
    public async Task WithNoDelayItUpdatesWheneverItFallsBehind()
    {
        await using Rig rig = await Rig.Create();
        LineIs(rig);
        string change = await rig.Report();
        await Set(rig, change, 0);

        await FallBehind(rig, change);
        await rig.Tick();
        await FallBehind(rig, change, "later");
        await rig.Tick();

        Assert.Equal(2, rig.Worker.Of<MoveChange>().Count);
    }

    [Fact]
    public async Task TurnedOnWhileBehindItUpdatesAtOnceActingForNobody()
    {
        await using Rig rig = await Rig.Create();
        string change = await Worked(rig);
        await FallBehind(rig, change);

        await Set(rig, change, day);

        Assert.True((await rig.Change(change)).Summary.IsUpdating);
        Assert.Equal("", await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Jobs.Single(job => job.Kind == JobKind.Update).UserId));

        await rig.Complete(change, JobKind.Update);

        ChangeView view = await rig.Change(change);
        Assert.Equal((ChangeState.Ready, 0), (view.Summary.State, view.Summary.Behind));
        Assert.Contains(view.Thread, entry => entry.Kind == ThreadEntryKind.Note && entry.Text == "Auto update started.");
    }

    [Fact]
    public async Task ItGoesOnAfterWhoeverTurnedItOnHasGone()
    {
        await using Rig rig = await Rig.Create();
        LineIs(rig);
        string change = await rig.Report("owner");
        await Set(rig, change, 0);
        await rig.Send("owner", new RemoveMember { SuiteId = rig.SuiteId, UserId = "developer" });

        await FallBehind(rig, change);
        await rig.Tick();

        Assert.Single(rig.Worker.Of<MoveChange>());
    }

    [Fact]
    public async Task ItsUpdateGoesAheadOfQueuedPromptsAfterTheTurnThatRuns()
    {
        await using Rig rig = await Rig.Create();
        LineIs(rig);
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        string first = rig.Job(change).JobId;
        rig.Worker.Emit(first, WorkerEventKind.Started);
        await rig.Pump();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Then this.", Queue = true });

        await FallBehind(rig, change);
        await Set(rig, change, day);
        Assert.Equal(0, Updates(rig, change));

        await rig.Complete(change);

        Assert.Equal(1, Updates(rig, change));
        Assert.Single((await rig.Change(change)).Queued);

        await rig.Complete(change, JobKind.Update);

        Assert.NotEqual(first, rig.Job(change).JobId);
        Assert.Empty((await rig.Change(change)).Queued);
    }

    [Fact]
    public async Task APromptSentToAChangeThatIsDueWaitsForTheUpdate()
    {
        await using Rig rig = await Rig.Create();
        string change = await Worked(rig);
        await Set(rig, change, day);
        await FallBehind(rig, change);
        rig.Time.Pass(TimeSpan.FromDays(1));

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "More." });

        Assert.Equal(1, Updates(rig, change));
        Assert.Single((await rig.Change(change)).Queued);
    }

    [Theory]
    [InlineData(ChangeState.Paused)]
    [InlineData(ChangeState.Failed)]
    [InlineData(ChangeState.Merged)]
    [InlineData(ChangeState.Cancelled)]
    public async Task SomeStatesAreLeftAlone(ChangeState state)
    {
        await using Rig rig = await Rig.Create();
        LineIs(rig);
        string change = await rig.Report();
        await Set(rig, change, 0);
        await rig.Store.Run(() =>
        {
            ChangeData data = rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!;
            data.State = state;
            data.Pause = state == ChangeState.Paused ? new() { Reason = "Paused" } : null;
            data.Missing = ["other"];
        });

        await rig.Tick();

        Assert.Empty(rig.Worker.Of<MoveChange>());
        Assert.Equal(0, Updates(rig, change));
    }

    [Fact]
    public async Task AFailedUpdateIsNotTriedAgainUntilTheLineMoves()
    {
        await using Rig rig = await Rig.Create();
        string change = await Worked(rig);
        await Set(rig, change, 0);
        await FallBehind(rig, change);
        await rig.Tick();
        rig.Worker.Emit(rig.Job(change, JobKind.Update).JobId, WorkerEventKind.Failed, item => item with { Text = "They cannot be reconciled." });
        await rig.Pump();

        rig.Time.Pass(TimeSpan.FromDays(2));
        await rig.Tick();
        await rig.Tick();

        Assert.Equal(1, Updates(rig, change));
        Assert.Equal("They cannot be reconciled.", (await rig.Change(change)).UpdateFailure);

        await FallBehind(rig, change, "later");
        await rig.Tick();

        Assert.Equal(2, Updates(rig, change));
    }

    [Fact]
    public async Task ItTakesWhoeverMayHaveTheChangesAgentWorkToTurnItOnAndThenUsesThatAgent()
    {
        await using Rig rig = await Rig.Create();
        AgentPick own = await rig.AddAgent("Mine", "owner", [[rig.EngineId]], isShared: false);
        LineIs(rig);
        string change = (await rig.Send("owner", new AddChange { ProductId = rig.ProductId, LineId = rig.LineId, Discussion = "Mine.", AgentId = own.AgentId, LevelId = own.LevelId })).Id;
        await rig.Store.Run(() =>
        {
            ChangeData data = rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!;
            data.HasFiles = true;
            data.OthersCanUse = false;
        });

        await Assert.ThrowsAsync<DevException>(() => Set(rig, change, 0));
        await Set(rig, change, 0, "owner");
        await FallBehind(rig, change);
        await rig.Tick();

        Assert.Equal(own.AgentId, await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Jobs.Single(job => job.Kind == JobKind.Update).Agent!.AgentId));
    }
}
