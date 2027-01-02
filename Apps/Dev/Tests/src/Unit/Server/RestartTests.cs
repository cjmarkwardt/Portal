namespace Markwardt.Portal.Dev.Tests;

/// <summary>What becomes of work whose runner, or the portal, was started again while it ran.</summary>
public sealed class RestartTests
{
    // The runner is there again having forgotten what it took.
    private static async Task Forget(Rig rig)
    {
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        await Poll(rig);
    }

    private static Task<RunnerJobs> Poll(Rig rig, params string[] active)
        => rig.Get<IRunnerService>().Poll(rig.Runner.Id, Rig.AppUrl, new() { Version = rig.RunnerVersion, IsIsolationReady = true, ActiveJobIds = active, Engines = -1 });

    private static int Jobs(Rig rig, JobKind kind)
        => rig.Runner.Jobs.Count(job => job.Kind == kind);

    private static async Task<string> Working(Rig rig)
    {
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        return change;
    }

    [Fact]
    public async Task ASideChatsQuestionIsAskedAgain()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        string chat = (await rig.Send("developer", new AskSideChat { ChangeId = change, Text = "How far?" })).Id;
        await rig.Runner.Take();

        await Forget(rig);
        await rig.Tick();
        await rig.Tick();

        Assert.Equal(2, Jobs(rig, JobKind.Chat));
        await rig.Complete(change, JobKind.Chat, "Far.");
        SideChatView view = await rig.Send("developer", new GetSideChat { ChatId = chat });
        Assert.Equal((null, "Far."), (view.Problem, view.Messages[^1].Text));
    }

    [Fact]
    public async Task AnUpdateIsTakenUpAgain()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(CountBehind)] = request => new BehindCounts { Changes = ((CountBehind)request).ChangeIds.ToDictionary(id => id, _ => (IReadOnlyList<string>)["other"]) };
        string change = await Working(rig);
        await rig.Complete(change);
        await rig.Merged();
        await rig.Send("developer", new UpdateChange { ChangeId = change });
        await rig.Runner.Take();

        await Forget(rig);
        ChangeView waiting = await rig.Change(change);
        await rig.Tick();
        await rig.Tick();

        Assert.Equal((true, (string?)null), (waiting.IsUpdateWaiting, waiting.UpdateFailure));
        Assert.Equal(2, Jobs(rig, JobKind.Update));
        Assert.True((await rig.Change(change)).Summary.IsUpdating);
    }

    [Fact]
    public async Task WorkSomeoneWasPausingStaysPaused()
    {
        await using Rig rig = await Rig.Create();
        string change = await Working(rig);
        rig.Worker.Emit(rig.Job(change).JobId, WorkerEventKind.Started);
        await rig.Pump();
        await rig.Send("developer", new PauseWork { ChangeId = change, Mode = PauseMode.Soft });

        await Forget(rig);
        await rig.Tick();
        await rig.Tick();

        ChangeView paused = await rig.Change(change);
        Assert.Equal((ChangeState.Paused, false, 1), (paused.Summary.State, paused.Pause!.AutoResumes, Jobs(rig, JobKind.Work)));
    }

    [Fact]
    public async Task WorkGoesOnOverARestartOfThePortalHoweverLongItWasAway()
    {
        await using Rig rig = await Rig.Create();
        string change = await Working(rig);
        string first = rig.Job(change).JobId;
        rig.Time.Pass(TimeSpan.FromHours(14));

        await rig.Restart();
        await rig.Tick();
        await rig.Complete(change);

        Assert.Equal((ChangeState.Ready, first, 1), ((await rig.Change(change)).Summary.State, rig.Job(change).JobId, Jobs(rig, JobKind.Work)));
    }

    [Fact]
    public async Task ALocalRunGoesOnOverARestartOfThePortal()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile { Actions = [new() { Name = "Play", Script = "Play.cs" }] };
        RunStarted started = await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Play", LineId = rig.LineId });
        string runner = (await rig.Get<IRunnerService>().Authenticate(started.Ticket!))!;
        await rig.Get<IRunnerService>().Claim(runner, new() { RunId = started.Id });
        rig.Time.Pass(TimeSpan.FromMinutes(20));

        await rig.Restart();
        await rig.Tick();

        Assert.NotNull(await rig.Get<IRunnerService>().Authenticate(started.Ticket!));
        Assert.Null((await rig.Send("developer", new GetRun { RunId = started.Id })).Problem);
    }

    [Fact]
    public async Task ARunnerStillDoingWhatWasCutOffIsToldToStop()
    {
        await using Rig rig = await Rig.Create();
        string change = await Working(rig);
        string current = rig.Job(change).JobId;

        RunnerJobs answer = await Poll(rig, current, "long-gone");

        RunnerJob stop = Assert.Single(answer.Jobs);
        Assert.Equal((RunnerJobKind.Cancel, "long-gone"), (stop.Kind, stop.TargetJobId));
    }

    [Fact]
    public async Task WorkWhoseRunnerWasNeverNotedToHaveItIsHandedOutAgain()
    {
        await using Rig rig = await Rig.Create();
        string change = await Working(rig);
        string first = rig.Job(change).JobId;
        await rig.Store.Run(() => rig.Store.Global.Runners.Find(rig.Runner.Id)!.Taken.Clear());

        await rig.Tick();
        await rig.Tick();

        Assert.NotEqual(first, rig.Job(change).JobId);
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
    }
}
