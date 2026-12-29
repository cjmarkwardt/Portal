namespace Markwardt.Portal.Dev.Tests;

/// <summary>Registered runners, the local engines on them and how suites use them.</summary>
public sealed class LocalEngineTests
{
    private static async Task<IReadOnlyList<EngineInfo>> Engines(Rig rig, string user = "owner")
        => (await rig.Send(user, new GetEngines { SuiteId = rig.SuiteId })).Engines.Where(engine => engine.IsLocal).ToList();

    private static async Task<(RunnerRig Runner, string Engine)> Added(Rig rig, bool isShared = false, string user = "developer")
    {
        RunnerRig runner = await RunnerRig.Register(rig, user);
        string engine = await runner.Engine(user);
        await rig.Send(user, new AddLocalEngine { SuiteId = rig.SuiteId, EngineId = engine, IsShared = isShared });
        return (runner, engine);
    }

    private static async Task<string> Working(Rig rig, string engine, string user = "developer")
    {
        string change = await rig.Report();
        await rig.Send(user, new SendPrompt { ChangeId = change, EngineId = engine, Text = "Fix it." });
        return change;
    }

    [Fact]
    public async Task OnlyADeveloperRegistersAndAComputerHasOneRegistrationForEachAccount()
    {
        await using Rig rig = await Rig.Create();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new CreatePairing()));
        RunnerRig first = await RunnerRig.Register(rig, "developer");
        RunnerRig again = await RunnerRig.Register(rig, "developer");
        RunnerRig other = await RunnerRig.Register(rig, "manager");

        Assert.Equal(first.Id, again.Id);
        Assert.NotEqual(first.Id, other.Id);
        Assert.Equal(first.Id, Assert.Single((await rig.Send("developer", new GetRunners())).Runners).Id);
        Assert.Equal(other.Id, Assert.Single((await rig.Send("manager", new GetRunners())).Runners).Id);
    }

    [Fact]
    public async Task ALocalEngineIsReadFromItsRunnerWhichThenGetsTheTool()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig runner = await RunnerRig.Register(rig, "developer");

        string engine = await runner.Engine("developer");
        await runner.Poll();

        RunnerJob install = Assert.Single(runner.Taken);
        Assert.Equal((RunnerJobKind.Install, "claude", engine), (install.Kind, install.Provider, install.EngineId));
        LocalEngine shown = Assert.Single(Assert.Single((await rig.Send("developer", new GetRunners())).Runners).Engines);
        Assert.Equal(("Mine", "sonnet"), (shown.Engine.Name, Assert.Single(shown.Engine.Models).Name));
        Assert.Empty(shown.Suites);
        Assert.DoesNotContain(rig.Worker.Of<ListProviderModels>(), request => request.Place == "Laptop");
    }

    [Fact]
    public async Task AKeyGoesToTheRunnerAndIsNotKept()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig runner = await RunnerRig.Register(rig, "developer");
        Task<IdResult> saving = rig.Send("developer", new SaveLocalEngine
        {
            RunnerId = runner.Id,
            Engine = new() { Id = "", Name = "Keyed", Provider = ProviderKind.Claude, IsLocal = true, ApiKey = "secret-key", Models = [new() { Name = "sonnet", Efforts = ["low"] }] },
        });

        await runner.Offer();
        RunnerQuery key = await runner.Answer(query => new() { QueryId = query.Id });
        string id = (await saving).Id;

        Assert.Equal((RunnerQueryKind.Key, "secret-key", id), (key.Kind, key.ApiKey, key.EngineId));
        EngineData kept = rig.Store.Global.Engines.Find(id)!;
        Assert.Equal(((string?)null, true), (kept.ApiKey, kept.HasKey));
    }

    [Fact]
    public async Task OnlyItsPersonPutsChangesOnAnEngineUnlessTheyLetEveryDeveloper()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig _, string engine) = await Added(rig);
        string change = await rig.Report();

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SendPrompt { ChangeId = change, EngineId = engine, Text = "Fix it." }));
        await rig.Send("developer", new AddLocalEngine { SuiteId = rig.SuiteId, EngineId = engine, IsShared = true });
        await rig.Send("manager", new SendPrompt { ChangeId = change, EngineId = engine, Text = "Fix it." });

        Assert.DoesNotContain(rig.Worker.Of<StartJob>(), job => job.Kind == JobKind.Work);
        Assert.Equal((true, false, "Laptop"), (Assert.Single(await Engines(rig, "manager")).IsShared, Assert.Single(await Engines(rig, "manager")).CanManage, Assert.Single(await Engines(rig)).RunnerName));
    }

    [Fact]
    public async Task AWaitingRunnerIsWokenWhenWorkIsQueuedForIt()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig runner, string engine) = await Added(rig);
        await runner.Poll();
        runner.Taken.Clear();

        Task<RunnerJobs> waiting = runner.Poll();
        await Task.Delay(100);
        Assert.False(waiting.IsCompleted);
        await Working(rig, engine);
        RunnerJobs woken = await waiting.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(RunnerJobKind.Work, Assert.Single(woken.Jobs).Kind);
        Assert.Equal(engine, woken.Jobs[0].EngineId);
    }

    [Fact]
    public async Task ASuiteThatTurnsLocalEnginesOffLosesThem()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig _, string engine) = await Added(rig);
        SuiteSettings settings = await rig.Send("owner", new GetSuiteSettings { SuiteId = rig.SuiteId });
        SaveSuiteSettings save = new() { SuiteId = rig.SuiteId, Name = settings.Name, SourceRole = settings.SourceRole, IsPublic = settings.IsPublic, StatusMinutes = settings.StatusMinutes, BackupLocation = settings.BackupLocation, BackupHours = settings.BackupHours, IsLocalOn = false };

        await rig.Send("owner", save);

        Assert.True(settings.IsLocalOn);
        Assert.Empty(await Engines(rig));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new AddLocalEngine { SuiteId = rig.SuiteId, EngineId = engine }));
        await rig.Send("owner", save with { IsLocalOn = true });
        Assert.Empty(await Engines(rig));
    }

    [Fact]
    public async Task AnOwnerRemovesAnEngineAndItsWorkIsLeftPausedToBeMoved()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig runner, string engine) = await Added(rig);
        string change = await Working(rig, engine);
        await runner.Poll();
        RunnerJob work = runner.Taken.Single(job => job.Kind == RunnerJobKind.Work);

        await rig.Send("owner", new RemoveEngine { SuiteId = rig.SuiteId, EngineId = engine });
        await runner.Poll(work.Id);

        Assert.Empty(await Engines(rig));
        Assert.Contains(runner.Taken, job => job.Kind == RunnerJobKind.Cancel && job.TargetJobId == work.Id);
        ChangeView view = await rig.Change(change);
        Assert.Equal(ChangeState.Paused, view.Summary.State);
        Assert.NotNull(rig.Store.Global.Engines.Find(engine));
    }

    [Fact]
    public async Task SomeoneNoLongerADeveloperTakesTheirEnginesAlong()
    {
        await using Rig rig = await Rig.Create();
        await Added(rig, true);

        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Reporter });

        Assert.Empty(await Engines(rig));
        Assert.Single((await rig.Send("developer", new GetRunners())).Runners.Single().Engines);
    }

    [Fact]
    public async Task UnregisteringRemovesTheEnginesAndTellsTheRunnerWhenItNextConnects()
    {
        await using Rig rig = await Rig.Create();
        (RunnerRig runner, string engine) = await Added(rig);

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new RemoveRunner { RunnerId = runner.Id }));
        await rig.Send("developer", new RemoveRunner { RunnerId = runner.Id });

        Assert.Empty(await Engines(rig));
        Assert.Null(rig.Store.Global.Engines.Find(engine));
        Assert.Empty((await rig.Send("developer", new GetRunners())).Runners);
        Assert.True((await runner.Poll()).IsUnregistered);
        Assert.Null(rig.Store.Global.Runners.Find(runner.Id));
    }

    [Fact]
    public async Task ASharedSignInStaysUntilNoEngineUsesIt()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig runner = await RunnerRig.Register(rig, "developer");
        string first = await runner.Engine("developer", "First");
        Task<IdResult> saving = rig.Send("developer", new SaveLocalEngine
        {
            RunnerId = runner.Id,
            Engine = new() { Id = "", Name = "Second", Provider = ProviderKind.Claude, IsLocal = true, SignInOf = first, Models = [new() { Name = "sonnet", Efforts = ["low"] }] },
        });
        await runner.Offer();
        string second = (await saving).Id;
        string signIn = rig.Store.Global.Engines.Find(first)!.SignInId!;
        await runner.Poll();
        runner.Taken.Clear();

        await rig.Send("developer", new RemoveLocalEngine { EngineId = first });
        await runner.Poll();
        await rig.Send("developer", new RemoveLocalEngine { EngineId = second });
        await runner.Poll();

        Assert.Equal([(first, (string?)null), (second, signIn)], runner.Taken.Where(job => job.Kind == RunnerJobKind.Forget).Select(job => (job.EngineId!, job.SignInId)));
    }

    [Fact]
    public async Task ALocalRunIsClaimedOnceWithItsTicket()
    {
        await using Rig rig = await Rig.Create();
        rig.Worker.Answers[typeof(ReadActions)] = _ => new ActionsFile { Actions = [new() { Name = "Play", Script = "Play.cs", IsRemote = false }] };

        RunStarted started = await rig.Send("developer", new RunAction { ProductId = rig.ProductId, Name = "Play", LineId = rig.LineId });

        IRunnerService runners = rig.Get<IRunnerService>();
        string principal = (await runners.Authenticate(started.Ticket!))!;
        Assert.Null(await runners.Authenticate(started.Ticket![..^1]));
        await Assert.ThrowsAsync<DevException>(() => runners.Claim(principal, new() { RunId = "other" }));
        RunnerJob job = await runners.Claim(principal, new() { RunId = started.Id });
        await Assert.ThrowsAsync<DevException>(() => runners.Claim(principal, new() { RunId = started.Id }));

        Assert.Equal((RunnerJobKind.Action, "Play.cs"), (job.Kind, job.Script));
        await runners.Finish(principal, new() { JobId = job.Id, Success = true });
        Assert.Equal(RunState.Succeeded, (await rig.Send("developer", new GetRun { RunId = started.Id })).State);
        Assert.Null(await runners.Authenticate(started.Ticket!));
    }
}
