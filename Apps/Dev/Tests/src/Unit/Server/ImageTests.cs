namespace Markwardt.Portal.Dev.Tests;

/// <summary>Images on their way between the runner whose work asks for them and the one their image engine is on.</summary>
public sealed class ImageTests
{
    private static readonly string id = new('a', 32);

    private static readonly byte[] png = [.. ImageServer.Png, 1, 2, 3, 4];

    private static async Task<string> Engine(Rig rig, string? runner = null, ImageEngineInfo? info = null)
        => (await rig.Send("owner", new SaveImageEngine { RunnerId = runner ?? rig.Runner.Id, Engine = info ?? new() { Id = "", Name = "Pictures", ApiKey = "key" } })).Id;

    private static async Task<RigJob> Job(Rig rig, string images, bool edits = true, string user = "developer", string? quality = null)
    {
        string agent = await rig.AddAgent(rig.Named($"Painter {Guid.NewGuid():N}", [[rig.EngineId]]) with { ImageEngineId = images, EditsImages = edits, ImageQuality = quality }, "owner");
        string change = await rig.Report();
        await rig.Send(user, new SetAgent { ChangeId = change, AgentId = agent });
        await rig.Send(user, new SendPrompt { ChangeId = change, Text = "Draw." });
        return rig.Job(change);
    }

    private static async Task<ImageAnswer> Make(Rig rig, RigJob job, ImageRequest? image = null)
    {
        Task<ImageAnswer> making = rig.Get<IImageExchanges>().Make(rig.Runner.Id, new() { JobId = job.JobId, Image = image ?? Request() });
        await rig.Serve(making);
        return await making;
    }

    private static ImageRequest Request(string? request = null)
        => new() { Id = request ?? id, Prompt = "A cat" };

    private static string Folder(Rig rig, RigJob job, string? request = null)
        => Path.Combine(rig.SuiteFolder(), "runner", job.JobId, "images", request ?? id);

    private static async Task Send(Rig rig, string runner, RigJob job, string name, string? request = null)
    {
        IImageExchanges images = rig.Get<IImageExchanges>();
        string target = await images.File(runner, job.JobId, request ?? id, name, true);
        string arrived = Path.Combine(rig.Folder, Guid.NewGuid().ToString("n"));
        await File.WriteAllBytesAsync(arrived, png);
        images.Keep(arrived, target);
    }

    private static Task<string> Fetch(Rig rig, string runner, RigJob job, string name)
        => rig.Get<IImageExchanges>().File(runner, job.JobId, id, name, false);

    // Has the rig's own runner make what it is asked for, with this much of it arriving.
    private static void Draws(Rig rig, int made = 1, int arriving = 1)
        => rig.Runner.Answers[RunnerQueryKind.Image] = query =>
        {
            string folder = Path.Combine(rig.SuiteFolder(), "runner", query.ImageJobId!, "images", query.Image!.Id);
            Directory.CreateDirectory(folder);
            for (int index = 0; index < arriving; index++)
            {
                File.WriteAllBytes(Path.Combine(folder, ImageFiles.Made(index)), png);
            }

            return new() { QueryId = query.Id, Images = [.. Enumerable.Repeat(new MadeImage(), made)] };
        };

    private static async Task<int> Used(Rig rig, string images)
        => (await rig.Send("owner", new GetRunners())).Runners.SelectMany(runner => runner.ImageEngines).Single(engine => engine.Engine.Id == images).Engine.Used;

    [Fact]
    public async Task TheFilesOfARequestGoBetweenItsTwoRunnersAndNoOther()
    {
        await using Rig rig = await Rig.Create();
        RunnerRig far = await RunnerRig.Register(rig, "owner", "Far");
        RunnerRig stranger = await RunnerRig.Register(rig, "manager", "Strange");
        Task<string> adding = Engine(rig, far.Id);
        await far.Answer(query => new() { QueryId = query.Id });
        string images = await adding;
        RigJob job = await Job(rig, images);
        IImageExchanges exchanges = rig.Get<IImageExchanges>();
        ImageRequest request = Request() with { Given = 1, HasMask = true };

        await Send(rig, rig.Runner.Id, job, "given-0");
        await Send(rig, rig.Runner.Id, job, "mask");
        await Assert.ThrowsAsync<DevException>(() => Send(rig, far.Id, job, "given-1"));
        await Assert.ThrowsAsync<DevException>(() => Fetch(rig, far.Id, job, "given-0"));
        await Assert.ThrowsAsync<DevException>(() => Send(rig, rig.Runner.Id, job, "../given-0"));
        await Assert.ThrowsAsync<DevException>(() => Send(rig, rig.Runner.Id, job, "given-0", "../../elsewhere"));

        Task<ImageAnswer> making = exchanges.Make(rig.Runner.Id, new() { JobId = job.JobId, Image = request });
        RunnerQuery query = Assert.Single((await far.Poll()).Queries);
        Assert.Equal((job.JobId, images, request with { Count = 1 }), (query.ImageJobId, query.EngineId, query.Image));
        Assert.Equal(png, await File.ReadAllBytesAsync(await Fetch(rig, far.Id, job, "given-0")));
        foreach (string other in (string[])[rig.Runner.Id, stranger.Id])
        {
            await Assert.ThrowsAsync<DevException>(() => Fetch(rig, other, job, "given-0"));
            await Assert.ThrowsAsync<DevException>(() => Fetch(rig, other, job, "made-0"));
            await Assert.ThrowsAsync<DevException>(() => Send(rig, other, job, "made-0"));
            await Assert.ThrowsAsync<DevException>(() => Send(rig, other, job, "given-0"));
        }

        await Send(rig, far.Id, job, "made-0");
        await rig.Get<IRunnerService>().Answered(far.Id, new() { QueryId = query.Id, Images = [new() { Seed = 3 }] });
        ImageAnswer answer = await making;
        ImageAnswer again = await exchanges.Make(rig.Runner.Id, new() { JobId = job.JobId, Image = request });

        Assert.Equal((true, null, 3), (answer.IsDone, answer.Problem, Assert.Single(answer.Images).Seed));
        Assert.Same(answer, again);
        Assert.Equal(1, await Used(rig, images));
        Assert.Equal(["made-0"], Directory.GetFiles(Folder(rig, job)).Select(Path.GetFileName));
        Assert.Equal(png, await File.ReadAllBytesAsync(await Fetch(rig, rig.Runner.Id, job, "made-0")));
        await Assert.ThrowsAsync<DevException>(() => Send(rig, far.Id, job, "made-1"));
        await Assert.ThrowsAsync<DevException>(() => Fetch(rig, stranger.Id, job, "made-0"));

        await exchanges.Drop(stranger.Id, new() { JobId = job.JobId, RequestId = id });
        Assert.True(Directory.Exists(Folder(rig, job)));
        await exchanges.Drop(rig.Runner.Id, new() { JobId = job.JobId, RequestId = id });
        Assert.False(Directory.Exists(Folder(rig, job)));
    }

    [Theory]
    [InlineData(true, 1, false, 0, "did not arrive")]
    [InlineData(true, 0, true, 0, "A mask goes with an image")]
    [InlineData(true, 17, false, 0, "At most 16")]
    [InlineData(true, -1, false, 0, "At most 16")]
    [InlineData(false, 1, false, 0, "may not change images")]
    [InlineData(true, 0, false, 32_001, "needs a description")]
    public async Task ARequestThatIsNotAllowedReachesNoImageEngine(bool edits, int given, bool hasMask, int length, string problem)
    {
        await using Rig rig = await Rig.Create();
        RigJob job = await Job(rig, await Engine(rig), edits);

        ImageAnswer answer = await Make(rig, job, Request() with { Given = given, HasMask = hasMask, Prompt = length > 0 ? new('x', length) : "A cat" });

        Assert.Contains(problem, answer.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Runner.Asked, query => query.Kind == RunnerQueryKind.Image);
        if (!edits)
        {
            await Assert.ThrowsAsync<DevException>(() => Send(rig, rig.Runner.Id, job, "given-0"));
        }
    }

    [Fact]
    public async Task WhatIsAskedForIsHeldToWhatThereIsAndToTheAgent()
    {
        await using Rig rig = await Rig.Create();
        Draws(rig, 4, 4);
        RigJob job = await Job(rig, await Engine(rig), quality: "High");

        await Make(rig, job, Request() with { Count = 50, Width = 1, Height = 100_000, Quality = "Draft", Capability = "Huge", Strength = 7 });

        RunnerQuery asked = rig.Runner.Asked.Single(query => query.Kind == RunnerQueryKind.Image);
        Assert.Equal(Request() with { Count = 4, Width = 64, Height = 4096, Quality = "High", Strength = 1 }, asked.Image);
        Assert.Equal(new ImageService(), asked.ImageService);
    }

    [Fact]
    public async Task OnlyWorkMakesImages()
    {
        await using Rig rig = await Rig.Create();
        Draws(rig);
        string images = await Engine(rig);
        RigJob work = await Job(rig, images, false);
        await rig.Send("developer", new AskSideChat { ChangeId = work.ChangeId, Text = "Draw.", AgentId = await rig.Store.Run(() => rig.Store.Suite(rig.SuiteId)!.Changes.Find(work.ChangeId)!.AgentId) });
        RigJob chat = rig.Runner.Jobs.Last(job => job.Kind == JobKind.Chat);

        Assert.Equal(new ImageOffer { Service = new() }, work.Handed.Images);
        Assert.Null(chat.Handed.Images);
        Assert.Equal("This work makes no images.", (await Make(rig, chat)).Problem);
        Assert.Equal("This work makes no images.", (await rig.Get<IImageExchanges>().Make((await RunnerRig.Register(rig, "owner", "Far")).Id, new() { JobId = work.JobId, Image = Request() })).Problem);
        Assert.Null((await Make(rig, work)).Problem);
    }

    [Fact]
    public async Task EveryImageCountsUpToTheLimitThatHoldsForWhoAsks()
    {
        await using Rig rig = await Rig.Create();
        Draws(rig);
        string images = await Engine(rig, info: new() { Id = "", Name = "Pictures", IsLocal = true, Server = "http://localhost:7860", FastModel = "a", StrongModel = "b", LimitImages = 2, SharedImages = 1 });
        RigJob others = await Job(rig, images);
        RigJob own = await Job(rig, images, user: "owner");
        await Send(rig, rig.Runner.Id, others, "given-0");

        ImageAnswer edited = await Make(rig, others, Request() with { Given = 1 });
        ImageAnswer again = await Make(rig, others, Request() with { Given = 1 });
        ImageAnswer refused = await Make(rig, others, Request(new('b', 32)));
        ImageAnswer allowed = await Make(rig, own);

        Assert.Equal(new ImageOffer { Service = new() { IsLocal = true, FastModel = "a", StrongModel = "b" }, MayEdit = true }, others.Handed.Images);
        Assert.Equal("http://localhost:7860", rig.Runner.Asked.First(query => query.Kind == RunnerQueryKind.Image).ImageService!.Server);
        Assert.Single(edited.Images);
        Assert.Same(edited, again);
        Assert.Contains("at its limit", refused.Problem, StringComparison.Ordinal);
        Assert.Single(allowed.Images);
        Assert.Equal(2, await Used(rig, images));
    }

    [Fact]
    public async Task AnImageThatDidNotArriveCountsAllTheSame()
    {
        await using Rig rig = await Rig.Create();
        Draws(rig, 2, 1);
        string images = await Engine(rig);
        RigJob job = await Job(rig, images);

        ImageAnswer lost = await Make(rig, job);
        rig.Runner.Answers[RunnerQueryKind.Image] = query => new() { QueryId = query.Id, Images = [new()], Problem = "It could not be sent." };
        ImageAnswer unsent = await Make(rig, job, Request(new('b', 32)));

        Assert.Equal("The image was made, but did not arrive.", lost.Problem);
        Assert.Empty(lost.Images);
        Assert.Equal("It could not be sent.", unsent.Problem);
        Assert.Equal(3, await Used(rig, images));
    }

    [Fact]
    public async Task AnImageMadeTooLateForAnyoneToTakeStillCounts()
    {
        await using Rig rig = await Rig.Create();
        string images = await Engine(rig);
        RigJob job = await Job(rig, images);
        rig.Runner.IsSilent = true;
        rig.Time.Speed = 300;
        Task<ImageAnswer> making = rig.Get<IImageExchanges>().Make(rig.Runner.Id, new() { JobId = job.JobId, Image = Request() });
        while (rig.Runner.Asked.All(query => query.Kind != RunnerQueryKind.Image))
        {
            await rig.Runner.Take();
        }

        ImageAnswer answer = await making;
        Assert.False(answer.IsDone);
        while (!answer.IsDone)
        {
            answer = await rig.Get<IImageExchanges>().Make(rig.Runner.Id, new() { JobId = job.JobId, Image = Request() });
        }

        RunnerQuery asked = rig.Runner.Asked.Single(query => query.Kind == RunnerQueryKind.Image);
        await rig.Get<IRunnerService>().Answered(rig.Runner.Id, new() { QueryId = asked.Id, Images = [new(), new()] });

        Assert.Contains("did not answer", answer.Problem, StringComparison.Ordinal);
        Assert.Equal(2, await Used(rig, images));
    }

    [Fact]
    public async Task AJobCannotFillTheDiskWithImagesItNeverAsksFor()
    {
        await using Rig rig = await Rig.Create();
        RigJob job = await Job(rig, await Engine(rig));
        foreach (char digit in "01234567")
        {
            await Send(rig, rig.Runner.Id, job, "given-0", new(digit, 32));
        }

        await Assert.ThrowsAsync<DevException>(() => Send(rig, rig.Runner.Id, job, "given-0"));

        Assert.Contains("Too many", (await Make(rig, job)).Problem, StringComparison.Ordinal);
        await Send(rig, rig.Runner.Id, job, "given-1", new('0', 32));
    }

    [Fact]
    public async Task ALocalImageEngineNeedsBothModelsAndItsOwnerIsTold()
    {
        await using Rig rig = await Rig.Create();
        Draws(rig);
        ImageEngineInfo info = new() { Id = "", Name = "Pictures", IsLocal = true, Server = "http://localhost:7860", FastModel = "a" };
        string images = await Engine(rig, info: info);
        RigJob job = await Job(rig, images);
        await rig.Tick();

        Assert.Null(job.Handed.Images);
        Assert.Contains("is not there", (await Make(rig, job)).Problem, StringComparison.Ordinal);
        Assert.Equal("The image engine needs its models picked", rig.Notices.Of("owner").Single(notice => notice.Thing == $"engine:{images}").Text);

        await Engine(rig, info: info with { Id = images, StrongModel = "b" });
        await rig.Tick();

        Assert.DoesNotContain(rig.Notices.Of("owner"), notice => notice.Thing == $"engine:{images}");
        Assert.Null((await Make(rig, job)).Problem);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AModelThatIsGoneGivesWayToAutomaticAndTheOwnerIsToldOnce(bool isListed)
    {
        await using Rig rig = await Rig.Create();
        string images = await Engine(rig, info: new() { Id = "", Name = "Pictures", ApiKey = "key", FastModel = "gpt-image-1", StrongModel = "gpt-image-2" });
        rig.Runner.Answers[RunnerQueryKind.Image] = query => new() { QueryId = query.Id, GoneModels = ["gpt-image-1", "other"], Problem = "None." };
        rig.Runner.Answers[RunnerQueryKind.ImageModels] = query => new() { QueryId = query.Id, Models = new() { Models = [new() { Name = "gpt-image-2" }] } };
        if (isListed)
        {
            // A key only tried out says nothing of the one kept.
            await rig.Send("owner", new ListImageModels { ImageEngineId = images, ApiKey = "other" });
            Assert.Equal("gpt-image-1", await rig.Store.Run(() => rig.Store.Global.ImageEngines.Find(images)!.FastModel));
            await rig.Send("owner", new ListImageModels { ImageEngineId = images });
        }
        else
        {
            await Make(rig, await Job(rig, images));
        }

        await rig.Tick();
        await rig.Tick();

        Assert.Equal((null, "gpt-image-2"), await rig.Store.Run(() => (rig.Store.Global.ImageEngines.Find(images)!.FastModel, rig.Store.Global.ImageEngines.Find(images)!.StrongModel)));
        (string user, PortalNotice notice) = Assert.Single(rig.Notices.Sent, item => item.Notice.Thing == $"engine:{images}:models");
        Assert.Equal(("owner", "OpenAI no longer offers gpt-image-1, so its newest model is used"), (user, notice.Text));
    }

    [Fact]
    public async Task ASuiteAgentTakesEditingFromTheAgentItUses()
    {
        await using Rig rig = await Rig.Create();
        string images = await Engine(rig);
        string painter = await rig.AddAgent(rig.Named("Painter", [[rig.EngineId]]) with { ImageEngineId = images, EditsImages = true }, "owner");
        string ours = (await rig.Send("owner", new SaveAgent { SuiteId = rig.SuiteId, Agent = new() { Id = "", Name = "Ours", Groups = [[new() { AgentId = painter }]] } })).Id;
        string change = await rig.Report();
        await rig.Send("developer", new SetAgent { ChangeId = change, AgentId = ours });
        await rig.Send("developer", new SendPrompt { ChangeId = change, Text = "Draw." });

        Assert.True(rig.Job(change).Handed.Images!.MayEdit);

        await rig.Send("owner", new RemoveImageEngine { ImageEngineId = images });

        AgentInfo left = (await rig.Send("owner", new GetAgents())).Agents.Single(agent => agent.Agent.Id == painter).Agent;
        Assert.Equal((null, false), (left.ImageEngineId, left.EditsImages));
    }

    [Fact]
    public async Task ARunnerOfAnotherVersionIsNotAskedForImages()
    {
        await using Rig rig = await Rig.Create();
        IRunnerAsks asks = rig.Get<IRunnerAsks>();
        using CancellationTokenSource stop = new();
        Task<ReportAnswer> asking = asks.Ask(rig.Runner.Id, new() { Id = "q", Kind = RunnerQueryKind.Image, Place = "Rig", Provider = ProviderKind.Claude }, cancellation: stop.Token);

        Assert.Empty(asks.Take(rig.Runner.Id, false));
        Assert.Single(asks.Take(rig.Runner.Id));

        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => asking);
    }

    [Theory]
    [InlineData(false, "gpt-image-2", null, "x", "gpt-image-2", "gpt-image-2")]
    [InlineData(false, null, null, null, null, null)]
    [InlineData(false, null, "x", "x", "x", "x")]
    [InlineData(false, null, "x", null, null, null)]
    [InlineData(true, null, "x", null, "x", "x")]
    [InlineData(true, null, "y", "x", "x", "x")]
    public void WhatAnImageEngineOrItsAgentsNamedBecomesBothModels(bool isLocal, string? model, string? first, string? second, string? fast, string? strong)
    {
        GlobalState global = new();
        global.ImageEngines.Add(new() { Id = "i", IsLocal = isLocal, Model = model });
        global.Agents.Add(new() { Id = "a", ImageEngineId = "i", ImageModel = first });
        global.Agents.Add(new() { Id = "b", ImageEngineId = "i", ImageModel = second });

        new ImageModelUpgrade().Apply(global);

        ImageEngineData engine = global.ImageEngines.Find("i")!;
        Assert.Equal((fast, strong, null), (engine.FastModel, engine.StrongModel, engine.Model));
        Assert.All(global.Agents.Peek(), agent => Assert.Null(agent.ImageModel));

        // Going back to Automatic stays.
        (engine.FastModel, engine.StrongModel) = (null, null);
        new ImageModelUpgrade().Apply(global);
        Assert.Null(engine.FastModel);
    }

    [Fact]
    public async Task NothingIsCarriedOverWhileThePreviousVersionMayComeBack()
    {
        await using Rig rig = await Rig.Create();
        string images = await Engine(rig);
        await rig.Store.Run(() => rig.Store.Global.ImageEngines.Find(images)!.Model = "gpt-image-2");
        rig.IsSettled = false;
        await rig.Restart();
        Assert.Equal(("gpt-image-2", null), await rig.Store.Run(() => (rig.Store.Global.ImageEngines.Find(images)!.Model, rig.Store.Global.ImageEngines.Find(images)!.FastModel)));

        rig.IsSettled = true;

        Assert.Equal((null, "gpt-image-2"), await rig.Store.Run(() => (rig.Store.Global.ImageEngines.Find(images)!.Model, rig.Store.Global.ImageEngines.Find(images)!.FastModel)));
    }
}
