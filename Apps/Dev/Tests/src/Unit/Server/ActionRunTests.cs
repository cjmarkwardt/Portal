namespace Markwardt.Portal.Dev.Tests;

public sealed class ActionRunTests
{
    private static async Task<Rig> Create()
    {
        Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile
        {
            Publish = "Publish.cs",
            Actions = [new() { Name = "Seed", Script = "Seed.cs", IsRemote = true }],
        };
        return rig;
    }

    [Fact]
    public async Task WhoSeesTheFilesListsAndRunsEveryActionAndNoOneElse()
    {
        await using Rig rig = await Create();

        ActionList listed = await rig.Send("developer", new GetActions { ProductId = rig.ProductId, LineId = rig.LineId });
        string run = (await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "seed", LineId = rig.LineId })).Id;

        Assert.Equal([("Publish", ActionKind.Publish), ("Seed", ActionKind.Custom)], listed.Actions.Select(action => (action.Name, action.Kind)));
        Assert.True(listed.CanRun);
        Assert.Equal("Seed.cs", Assert.Single(rig.Worker.Of<RunScript>(), job => job.JobId == run).Script);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetActions { ProductId = rig.ProductId, LineId = rig.LineId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new RunAction { ProductId = rig.ProductId, Name = "Seed", LineId = rig.LineId }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new GetRun { RunId = run }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Publish", LineId = rig.LineId }));
    }

    [Fact]
    public async Task BelowDeveloperTheSourceGivesNoRunningOnTheServer()
    {
        await using Rig rig = await Create();
        await rig.Send("owner", new SetProductAccess { ProductId = rig.ProductId, SourceRole = Role.None });
        GetActions get = new() { ProductId = rig.ProductId, LineId = rig.LineId };

        ActionList listed = await rig.Send("reporter", get);
        ActionList anonymous = await rig.Send(null, get);

        Assert.Equal((true, false), (listed.CanRun, listed.CanRunOnServer));
        Assert.Equal((false, false), (anonymous.CanRun, anonymous.CanRunOnServer));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new RunAction { ProductId = rig.ProductId, Name = "Seed", LineId = rig.LineId }));
        Assert.Empty(rig.Worker.Of<RunScript>());
    }

    [Fact]
    public async Task AChangeNothingWorkedOnHasNoActions()
    {
        await using Rig rig = await Create();
        string change = await rig.Report();

        ActionList listed = await rig.Send("developer", new GetActions { ProductId = rig.ProductId, ChangeId = change });

        Assert.Empty(listed.Actions);
        Assert.Empty(rig.Worker.Of<ReadActions>());
    }

    [Fact]
    public async Task AFinishedRunIsForgottenAfterAnHour()
    {
        await using Rig rig = await Create();
        string run = (await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Seed", LineId = rig.LineId })).Id;
        rig.Time.Pass(TimeSpan.FromHours(2));
        await rig.Tick();
        Assert.Equal(RunState.Waiting, (await rig.Send("developer", new GetRun { RunId = run })).State);
        rig.Worker.Emit(run, WorkerEventKind.Finished, item => item with { Success = true });
        await rig.Pump();

        rig.Time.Pass(TimeSpan.FromMinutes(59));
        await rig.Tick();
        Assert.Equal(RunState.Succeeded, (await rig.Send("developer", new GetRun { RunId = run })).State);
        rig.Time.Pass(TimeSpan.FromMinutes(2));
        await rig.Tick();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new GetRun { RunId = run }));
        Assert.False(Directory.Exists(Path.Combine(rig.Folder, "suite", "runs", run)));
    }

    [Fact]
    public async Task ALocalRunSaysHowFarItIsAndIsOnlyLostOnceItAsksForNothing()
    {
        await using Rig rig = await Create();
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile { Actions = [new() { Name = "Play", Script = "Play.cs", IsRemote = false }] };
        RunStarted started = await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Play", LineId = rig.LineId });
        IRunnerService runners = rig.Get<IRunnerService>();
        string runner = (await runners.Authenticate(started.Ticket!))!;
        await runners.Claim(runner, new() { RunId = started.Id });

        // Fetching files sends no report, so each request has to count.
        for (int minute = 0; minute < 6; minute++)
        {
            rig.Time.Pass(TimeSpan.FromMinutes(1));
            Assert.NotNull(await runners.Authenticate(started.Ticket!));
            await rig.Tick();
        }

        Assert.Equal(RunState.Waiting, (await rig.Send("developer", new GetRun { RunId = started.Id })).State);
        await runners.Report(runner, new() { JobId = started.Id, Activity = "Downloading files", Progress = 40 });
        RunInfo fetching = await rig.Send("developer", new GetRun { RunId = started.Id });
        rig.Time.Pass(TimeSpan.FromMinutes(3));
        await rig.Tick();
        RunInfo lost = await rig.Send("developer", new GetRun { RunId = started.Id });

        Assert.Equal((RunState.Running, "Downloading files", 40), (fetching.State, fetching.Activity, fetching.Progress));
        Assert.Equal((RunState.Failed, "The runner stopped before the run ended."), (lost.State, lost.Problem));
        Assert.Null(lost.Activity);
        Assert.Null(lost.Progress);
    }

    [Fact]
    public async Task ASecretGoesToTheActionsNamedForIt()
    {
        await using Rig rig = await Create();
        await rig.Send("owner", new SaveSecret { ProductId = rig.ProductId, Name = "KEY", Value = "value", Actions = ["SEED", "Setup", " "] });

        await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Seed", LineId = rig.LineId });

        Assert.Equal("value", Assert.Single(rig.Worker.Of<RunScript>()).Secrets!["KEY"]);
        Assert.Equal(["SEED"], Assert.Single((await rig.Send("owner", new GetProduct { ProductId = rig.ProductId })).Secrets).Actions);
    }
}
