namespace Markwardt.Portal.Dev.Tests;

/// <summary>Agents, their levels, and how work goes to them.</summary>
public sealed class AgentTests
{
    private static async Task<string> Given(Rig rig, AgentPick agent, string prompt = "Fix it.", string user = "developer")
    {
        string change = await rig.Report();
        await rig.Send(user, new SetAgent { ChangeId = change, Pick = agent });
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
        AgentPick agent = await rig.AddAgent("Pair", "owner", [[one, two], [spare]]);
        async Task<string> Next() => rig.Job(await Given(rig, agent)).Engine.EngineId;

        List<string> used = [await Next(), await Next(), await Next()];
        await Block(rig, one);
        used.Add(await Next());
        await Block(rig, two);
        used.Add(await Next());

        Assert.Equal([one, two, one, two, spare], used);
    }

    [Fact]
    public async Task ALevelFallsBackWhenItsEngineReachesItsLimitAndTheChangeCarriesOn()
    {
        await using Rig rig = await Rig.Create();
        string one = await rig.AddEngine("One");
        string two = await rig.AddEngine("Two");
        AgentPick agent = await rig.AddAgent("Backed", "owner", [[one], [two]]);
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
    public async Task AnotherAgentDropsTheConversationsAndAnotherLevelKeepsThem()
    {
        await using Rig rig = await Rig.Create();
        AgentPick agent = await rig.AddAgent("Two levels", "owner", [rig.Level([[rig.EngineId]]), rig.Level([[rig.EngineId]], "Deep", "high")]);
        string deep = (await rig.Send("owner", new GetAgents())).Agents.Single(item => item.Agent.Id == agent.AgentId).Agent.Levels.Single(level => level.Name == "Deep").Id;
        string change = await Given(rig, agent);
        await rig.Complete(change);
        int Forgotten() => rig.Runner.Controls.Count(control => control.Kind == RunnerJobKind.ForgetConversations && control.SessionKey == change);

        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = agent with { LevelId = deep } });
        int afterLevel = Forgotten();
        await rig.Send("developer", new SetAgent { ChangeId = change, Pick = rig.Agent });

        Assert.Equal((0, 1), (afterLevel, Forgotten()));
    }

    [Fact]
    public async Task OnlyAHostAddsAgentsAndTheOwnerOfAnUnsharedOneSaysWhetherOthersUseTheirChanges()
    {
        await using Rig rig = await Rig.Create();
        string engine = await rig.AddEngine("Theirs", "developer");

        await Assert.ThrowsAsync<DevException>(() => rig.AddAgent("Early", "developer", [[engine]]));
        await rig.Send("owner", new SetMemberRole { SuiteId = rig.SuiteId, UserId = "developer", Role = Role.Host });
        AgentPick agent = await rig.AddAgent("Mine", "developer", [[engine]], false);
        string change = await Given(rig, agent);
        await rig.Complete(change);
        SendPrompt more = new() { ChangeId = change, Text = "More." };
        SetOthersCanUse stop = new() { ChangeId = change, Allowed = false };

        await Assert.ThrowsAsync<DevException>(() => rig.Send("manager", new SetAgent { ChangeId = change, Pick = agent }));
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
        using (MemoryStream content = new("half done"u8.ToArray()))
        {
            await runners.Upload(rig.Runner.Id, job.JobId, "a.cs", content);
        }

        await runners.Report(rig.Runner.Id, new() { JobId = job.JobId, Changed = [new() { Product = "App", Path = "a.cs", Sha256 = "x", Size = 9 }], Deleted = [] });
        rig.Runner.IsAway = true;
        rig.Time.Pass(TimeSpan.FromMinutes(10));
        await rig.Tick();
        ChangeView lost = await rig.Change(change);
        rig.Runner.IsAway = false;
        await rig.Tick();
        await rig.Tick();

        Assert.True(lost.CheckpointBehind);
        Assert.Contains(rig.Worker.Of<ApplyWork>(), work => work.ChangeId == change && work.Changed.Any(file => file.Path == "a.cs"));
        Assert.Null(rig.Store.Suite(rig.SuiteId)!.Changes.Find(change)!.Unapplied);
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
        Assert.Empty(rig.Worker.Of<BuildRelease>());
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
            (Stream Content, long Size) found = (await runners.Blob(rig.Runner.Id, job.JobId, id))!.Value;
            await using Stream stream = found.Content;
            Assert.Equal("notes", await new StreamReader(stream).ReadToEndAsync());
        }
    }

    [Theory]
    [InlineData(null, "gpt-image-2.5-flare")]
    [InlineData("gpt-image-2.6-sunburst", "gpt-image-2.6-sunburst")]
    public async Task AnImageIsMadeWithTheModelOfTheLevelOrElseThatOfTheImageEngine(string? named, string used)
    {
        await using Rig rig = await Rig.Create();
        string images = (await rig.Send("owner", new SaveImageEngine
        {
            RunnerId = rig.Runner.Id,
            Engine = new() { Id = "", Name = "Pictures", IsLocal = true, Server = "http://localhost:7860", Model = "gpt-image-2.5-flare" },
        })).Id;
        AgentPick agent = await rig.AddAgent("Painter", "owner", [rig.Level([[rig.EngineId]]) with { ImageEngineId = images, ImageModel = named }]);
        rig.Runner.Answers[RunnerQueryKind.Image] = query => new() { QueryId = query.Id, Images = ["aGVsbG8="] };
        RigJob job = rig.Job(await Given(rig, agent, user: "owner"));

        Task<ImageAnswer> making = rig.Get<IRunnerService>().Image(rig.Runner.Id, new() { JobId = job.JobId, Image = new() { Id = "1", Prompt = "A cat" } });
        await rig.Serve(making);
        await making;

        Assert.Equal(used, rig.Runner.Asked.Single(query => query.Kind == RunnerQueryKind.Image).Image!.Model);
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
        Assert.Equal(((string?)null, "typed", false), (asked.EngineId, asked.ApiKey, asked.Image!.IsLocal));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("reporter", request));
        await Assert.ThrowsAsync<DevException>(() => rig.Send("developer", request));
    }

    [Fact]
    public async Task ImagesAreMadeByTheImageEngineOfTheLevelUpToTheLimitThatHoldsForWhoAsks()
    {
        await using Rig rig = await Rig.Create();
        string images = (await rig.Send("owner", new SaveImageEngine
        {
            RunnerId = rig.Runner.Id,
            Engine = new() { Id = "", Name = "Pictures", IsLocal = true, Server = "http://localhost:7860", LimitImages = 2, SharedImages = 1 },
        })).Id;
        AgentPick agent = await rig.AddAgent("Painter", "owner", [rig.Level([[rig.EngineId]]) with { ImageEngineId = images, ImageQuality = "High" }]);
        rig.Runner.Answers[RunnerQueryKind.Image] = query => new() { QueryId = query.Id, Images = ["aGVsbG8="] };
        async Task<ImageAnswer> Make(RigJob job, string id)
        {
            Task<ImageAnswer> making = rig.Get<IRunnerService>().Image(rig.Runner.Id, new() { JobId = job.JobId, Image = new() { Id = id, Prompt = "A cat" } });
            await rig.Serve(making);
            return await making;
        }

        RigJob others = rig.Job(await Given(rig, agent));
        RigJob own = rig.Job(await Given(rig, agent, user: "owner"));
        ImageAnswer first = await Make(others, "1");
        ImageAnswer refused = await Make(others, "2");
        ImageAnswer allowed = await Make(own, "3");

        Assert.True(others.Handed.MakesImages);
        Assert.Equal("aGVsbG8=", Assert.Single(first.Images));
        Assert.Contains("at its limit", refused.Problem, StringComparison.Ordinal);
        Assert.Single(allowed.Images);
        RunnerQuery asked = rig.Runner.Asked.First(query => query.Kind == RunnerQueryKind.Image);
        Assert.Equal(("High", true, "A cat"), (asked.Image!.Quality, asked.Image.IsLocal, asked.Image.Prompt));
    }
}
