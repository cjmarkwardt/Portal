namespace Markwardt.Portal.Dev.Tests;

/// <summary>Agents, and how work goes to them.</summary>
public sealed class AgentTests
{
    private static async Task<string> Given(Rig rig, string agent, string prompt = "Fix it.", string user = "developer")
    {
        string change = await rig.Report();
        await rig.Send(user, new SetAgent { ChangeId = change, AgentId = agent });
        await rig.Send(user, new SendPrompt { ChangeId = change, Text = prompt });
        return change;
    }

    private static async Task Block(Rig rig, string engine)
        => await rig.Store.Run(() => rig.Store.Global.Engines.Find(engine)!.BlockedUntil = rig.Time.GetUtcNow().AddDays(1));

    [Fact]
    public async Task TheEnginesOfAGroupTakeTurnsAndTheNextGroupServesOnlyWhenNoneOfThemCan()
    {
        await using Rig rig = await Rig.Create();
        string one = await rig.AddEngine("One");
        string two = await rig.AddEngine("Two");
        string spare = await rig.AddEngine("Spare");
        string agent = await rig.AddAgent("Pair", "owner", [[one, two], [spare]]);
        async Task<string> Next() => rig.Job(await Given(rig, agent)).Engine.EngineId;

        List<string> used = [await Next(), await Next(), await Next()];
        await Block(rig, one);
        used.Add(await Next());
        await Block(rig, two);
        used.Add(await Next());

        Assert.Equal([one, two, one, two, spare], used);
    }

    [Fact]
    public async Task AnAgentFallsBackWhenItsEngineReachesItsLimitAndTheChangeCarriesOn()
    {
        await using Rig rig = await Rig.Create();
        string one = await rig.AddEngine("One");
        string two = await rig.AddEngine("Two");
        string agent = await rig.AddAgent("Backed", "owner", [[one], [two]]);
        string change = await Given(rig, agent);
        RigJob first = rig.Job(change);
        DateTimeOffset resets = rig.Time.GetUtcNow().AddHours(5);

        rig.Worker.Emit(first.JobId, WorkerEventKind.LimitReached, item => item with { ResetsAt = resets });
        await rig.Pump();

        RigJob second = rig.Job(change);
        Assert.Equal((one, two), (first.Engine.EngineId, second.Engine.EngineId));
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
        Assert.Equal(resets, rig.Store.Global.Engines.Find(one)!.BlockedUntil);
    }

    [Fact]
    public async Task AChangeKeepsItsConversationWithAnEngineWhicheverAgentPicksIt()
    {
        await using Rig rig = await Rig.Create();
        string other = await rig.AddEngine("Other");
        string deep = await rig.AddAgent(rig.Named("Deep", [[rig.EngineId]], "high"), "owner");
        string elsewhere = await rig.AddAgent("Elsewhere", "owner", [[other]]);
        string change = await Given(rig, rig.AgentId);
        await rig.Complete(change);
        async Task Next(string agent)
        {
            await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = agent });
            await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "More." });
        }

        await Next(elsewhere);
        await rig.Complete(change);
        await Next(deep);
        (IEnumerable<string> known, string? missed) = await rig.Store.Run(() =>
            (rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.Sessions.Keys.ToList(), rig.Store.Suite(rig.SuiteId)!.Jobs.Find(rig.Job(change).JobId)!.Missed));

        Assert.Equal(rig.EngineId, rig.Job(change).Engine.EngineId);
        Assert.Equal(new[] { rig.EngineId, other }.Order(), known.Order());
        Assert.NotNull(missed);
        Assert.DoesNotContain(rig.Runner.Controls, control => control.Kind == RunnerJobKind.ForgetConversations);
    }

    [Fact]
    public async Task AnAgentGoesThroughTheAgentsItNamesAndNoneMayComeBackToItself()
    {
        await using Rig rig = await Rig.Create();
        string spare = await rig.AddEngine("Spare");
        AgentInfo Naming(string name, string id, params string[] agents) => new() { Id = id, Name = name, Groups = [.. agents.Select(agent => (IReadOnlyList<AgentTarget>)[new() { AgentId = agent }])] };
        string last = await rig.AddAgent("Last", "owner", [[spare]]);
        string middle = await rig.AddAgent(Naming("Middle", "", rig.AgentId, last), "owner");
        string top = await rig.AddAgent(Naming("Top", "", middle), "owner");

        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SaveAgent { Agent = Naming("Last", last, last) }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("owner", new SaveAgent { Agent = Naming("Last", last, top) }));
        string first = rig.Job(await Given(rig, top)).Engine.EngineId;
        await Block(rig, rig.EngineId);
        string second = rig.Job(await Given(rig, top)).Engine.EngineId;

        Assert.Equal((rig.EngineId, spare), (first, second));
    }

    [Fact]
    public async Task AgentsThatNameEachOtherAllTheSameStillHaveTheirOwnEngines()
    {
        await using Rig rig = await Rig.Create();
        string one = await rig.AddAgent("One", "owner", [[rig.EngineId]]);
        string two = await rig.AddAgent(new AgentInfo { Id = "", Name = "Two", Groups = [[new() { AgentId = one }]] }, "owner");

        await rig.Store.Run(() => rig.Store.Global.Agents.Find(one)!.Groups = [[new() { AgentId = two }], [new() { EngineId = rig.EngineId }]]);

        Assert.Equal(rig.EngineId, rig.Job(await Given(rig, one)).Engine.EngineId);
        Assert.Equal(rig.EngineId, rig.Job(await Given(rig, two)).Engine.EngineId);
    }

    [Fact]
    public async Task AnAgentShowsTheModelsOfEachGroup()
    {
        await using Rig rig = await Rig.Create();
        string codex = await rig.AddEngine("Codex", provider: ProviderKind.Codex);
        string agent = await rig.AddAgent("Backed", "owner", [[rig.EngineId], [codex]]);

        AgentView view = (await rig.Send("developer", new GetSuiteAgents { SuiteId = rig.SuiteId })).Agents.Single(item => item.Agent.Id == agent);

        Assert.Equal([(ProviderKind.Claude, "sonnet", "medium"), (ProviderKind.Codex, "sonnet", "medium")],
            view.Usage.Groups.Select(group => Assert.Single(group.Models)).Select(model => (model.Provider, model.Model, model.Effort)));
    }

    [Fact]
    public async Task OnlyAHostAddsAgentsAndTheOwnerOfAnUnsharedOneSaysWhetherOthersUseTheirChanges()
    {
        await using Rig rig = await Rig.Create();
        string engine = await rig.AddEngine("Theirs", "developer");

        await Assert.ThrowsAsync<DevException>(() => rig.AddAgent("Early", "developer", [[engine]]));
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Host });
        string agent = await rig.AddAgent("Mine", "developer", [[engine]], false);
        string change = await Given(rig, agent);
        await rig.Complete(change);
        SendPrompt more = new() { ChangeId = change, Text = "More." };
        SetOthersCanUse stop = new() { ChangeId = change, Allowed = false };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetAgent { ChangeId = change, AgentId = agent }));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", stop));
        await rig.Send("developer", stop);
        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", more));
        await rig.Send("developer", stop with { Allowed = true });
        await rig.Send("manager", more);

        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task WorkWaitsForARunnerAndResumesByItself()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        rig.Runner.IsAway = true;
        rig.Time.Pass(TimeSpan.FromMinutes(5));

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        ChangeView waiting = await rig.Change(change);
        rig.Runner.IsAway = false;
        await rig.Tick();
        await rig.Tick();

        Assert.Equal((ChangeState.Paused, "Waiting for a runner."), (waiting.Summary.State, waiting.Pause!.Reason));
        Assert.Equal(ChangeState.Working, (await rig.Change(change)).Summary.State);
        Assert.NotNull(rig.Job(change));
    }

    [Fact]
    public async Task WorkSentBackDuringATurnIsTakenInWhenTheRunnerIsLost()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        RigJob job = rig.Job(change);
        IRunnerService runners = rig.Get<IRunnerService>();
        await runners.Pushed(rig.Runner.Id, job.JobId, "half", await runners.Push(rig.Runner.Id, job.JobId, "half", "pack"));
        await Assert.ThrowsAsync<DevException>(() => runners.Report(rig.Runner.Id, new() { JobId = job.JobId, Pushed = "other" }));
        await runners.Report(rig.Runner.Id, new() { JobId = job.JobId, Pushed = "half" });
        rig.Runner.IsAway = true;
        rig.Time.Pass(TimeSpan.FromMinutes(10));
        await rig.Tick();
        ChangeView lost = await rig.Change(change);
        rig.Runner.IsAway = false;
        await rig.Tick();
        await rig.Tick();

        Assert.True(lost.CheckpointBehind);
        Assert.Contains(rig.Worker.Of<ApplyWork>(), work => work.ChangeId == change && work.Commit == "half");
        Assert.Null(rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.Unapplied);
    }

    [Fact]
    public async Task WorkThatEndsWhileTheWorkerIsAwayIsTakenInOnceItIsBack()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        RigJob job = rig.Job(change);
        IRunnerService runners = rig.Get<IRunnerService>();
        await runners.Pushed(rig.Runner.Id, job.JobId, "whole", await runners.Push(rig.Runner.Id, job.JobId, "whole", "pack"));
        FinishJob finish = new() { JobId = job.JobId, Success = true, Summary = "Done.", Pushed = "whole" };
        Func<object, object> applied = rig.Worker.Answers[typeof(ApplyWork)];

        rig.Worker.Answers[typeof(ApplyWork)] = _ => throw new DevException("The Dev worker cannot be reached.", 503);
        DevException later = await Assert.ThrowsAsync<DevException>(() => runners.Finish(rig.Runner.Id, finish));
        ChangeState meanwhile = (await rig.Change(change)).Summary.State;
        rig.Worker.Answers[typeof(ApplyWork)] = applied;
        await runners.Finish(rig.Runner.Id, finish);

        Assert.Equal(503, later.Status);
        Assert.Equal(ChangeState.Working, meanwhile);
        Assert.Equal(ChangeState.Ready, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task CutOffWorkIsKeptWhileTheWorkerIsAway()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        RigJob job = rig.Job(change);
        IRunnerService runners = rig.Get<IRunnerService>();
        ChangeData Stored() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!;
        await runners.Pushed(rig.Runner.Id, job.JobId, "half", await runners.Push(rig.Runner.Id, job.JobId, "half", "pack"));
        await runners.Report(rig.Runner.Id, new() { JobId = job.JobId, Pushed = "half" });
        rig.Runner.IsAway = true;
        rig.Time.Pass(TimeSpan.FromMinutes(10));
        await rig.Tick();
        Func<object, object> applied = rig.Worker.Answers[typeof(ApplyWork)];
        rig.Worker.Answers[typeof(ApplyWork)] = _ => throw new DevException("The Dev worker cannot be reached.", 503);
        rig.Runner.IsAway = false;

        await Assert.ThrowsAsync<DevException>(async () =>
        {
            await rig.Tick();
            await rig.Tick();
        });
        bool isKept = Stored().Unapplied is not null;
        rig.Worker.Answers[typeof(ApplyWork)] = applied;
        await runners.Manifest(rig.Runner.Id, Stored().JobId!);

        Assert.True(isKept);
        Assert.Null(Stored().Unapplied);
    }

    [Fact]
    public async Task AWaitingMergeCanBeTakenOut()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Report();
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it." });
        await rig.Complete(change);
        await rig.Send("developer", new SetComplete { ChangeId = change, Complete = true });
        await Block(rig, rig.EngineId);
        await rig.Send("developer", new MergeChange { ChangeId = change });
        ChangeState queued = (await rig.Change(change)).Summary.State;

        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", new WithdrawMerge { ChangeId = change }));
        await rig.Send("developer", new WithdrawMerge { ChangeId = change });

        Assert.Equal((ChangeState.Merging, ChangeState.Complete), (queued, (await rig.Change(change)).Summary.State));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new WithdrawMerge { ChangeId = change }));
    }

    [Fact]
    public async Task AWaitingReleaseCanBeWithdrawn()
    {
        await using Rig rig = await Rig.Create();
        string change = await rig.Merged();
        await Block(rig, rig.EngineId);
        string release = (await rig.Send("manager", new MakeRelease { LineId = rig.LineId, Notes = "Notes" })).Id;

        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", new WithdrawRelease { ReleaseId = release }));
        await rig.Send("manager", new WithdrawRelease { ReleaseId = release });

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new GetRelease { ReleaseId = release }));
        Assert.Empty(rig.Runner.Scripts);
        Assert.Equal(ChangeState.Merged, (await rig.Change(change)).Summary.State);
    }

    [Fact]
    public async Task TheAttachmentsOfAPromptReachTheRunnerAlsoOfOneSentToRunningWork()
    {
        await using Rig rig = await Rig.Create();
        IAttachments attachments = rig.Get<IAttachments>();
        Caller developer = new() { User = rig.AddUser("developer"), AppUrl = Rig.AppUrl, PortalUrl = "https://portal.test/" };
        async Task<string> Attach(string name)
        {
            using MemoryStream content = new("notes"u8.ToArray());
            return (await attachments.Upload(rig.SuiteId, name, content, developer)).Id;
        }

        string change = await rig.Report();
        string first = await Attach("first.txt");
        string second = await Attach("second.txt");

        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Fix it.", AttachmentIds = [first] });
        RigJob job = rig.Job(change);
        IRunnerService runners = rig.Get<IRunnerService>();
        SourceManifest manifest = await runners.Manifest(rig.Runner.Id, job.JobId);
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "And this.", AttachmentIds = [second] });

        Assert.Equal((first, "first.txt"), Assert.Single(manifest.Attachments.Select(item => (item.Id, item.Name))));
        Assert.Equal((second, "second.txt"), Assert.Single(Assert.Single(rig.Runner.Sent).Attachments.Select(item => (item.Id, item.Name))));
        foreach (string id in (string[])[first, second])
        {
            Assert.Equal("notes", await File.ReadAllTextAsync((await runners.Attachment(rig.Runner.Id, job.JobId, id))!));
        }
    }

    [Fact]
    public async Task TheModelsOfAnImageEngineBeingAddedAreListedWithTheKeyTypedByADeveloperOnTheirOwnRunner()
    {
        await using Rig rig = await Rig.Create();
        rig.Runner.Answers[RunnerQueryKind.ImageModels] = query => new() { QueryId = query.Id, Models = new() { Models = [new() { Name = "gpt-image-2.6-flare" }] } };
        ListImageModels request = new() { RunnerId = rig.Runner.Id, ApiKey = " typed " };

        Task<ModelList> listing = rig.Send("owner", request);
        await rig.Serve(listing);

        Assert.Equal("gpt-image-2.6-flare", Assert.Single((await listing).Models).Name);
        RunnerQuery asked = rig.Runner.Asked.Single(query => query.Kind == RunnerQueryKind.ImageModels);
        Assert.Equal(((string?)null, "typed", false), (asked.EngineId, asked.ApiKey, asked.ImageService!.IsLocal));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", request));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", request));
    }
}
