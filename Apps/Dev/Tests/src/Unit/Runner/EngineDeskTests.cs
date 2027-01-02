namespace Markwardt.Portal.Dev.Tests;

/// <summary>Which engines of a registration cannot work for want of a key or a sign-in.</summary>
public sealed class EngineDeskTests
{
    private readonly Mock<ILocalWorker> worker = new();

    private readonly Mock<IAccountStore> accounts = new();

    private readonly Mock<IModelServers> servers = new();

    [Fact]
    public async Task AnEngineWithoutItsKeySignInOrToolIsUnreadyAndAProviderIsAskedAboutOnce()
    {
        accounts.Setup(item => item.Find("registration", "kept", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret { ApiKey = "key" });
        accounts.Setup(item => item.Find("registration", "missing", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret());
        List<(ProviderKind, string?)> asked = [];
        worker.Setup(item => item.Send(It.IsAny<IRequest<ProviderState>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IRequest<ProviderState> request, CancellationToken _) =>
            {
                RunProviderAction step = (RunProviderAction)request;
                asked.Add((step.Provider, step.SignIn));
                return new ProviderState { Provider = step.Provider, IsInstalled = step.Provider != ProviderKind.Local, IsOutdated = step.Provider == ProviderKind.Codex, IsSignedIn = step.SignIn != "out", IsUnknown = step.SignIn == "unknown" };
            });
        EngineDesk desk = new(worker.Object, accounts.Object, servers.Object, Mock.Of<IWorkerFeed>(), Mock.Of<IImageRelay>(), TextWriter.Null);
        RunnerAccount[] engines =
        [
            new() { Id = "kept", Provider = ProviderKind.Claude, UsesKey = true },
            new() { Id = "missing", Provider = ProviderKind.Claude, UsesKey = true },
            new() { Id = "signed-in", Provider = ProviderKind.Claude, SignInId = "in" },
            new() { Id = "signed-out", Provider = ProviderKind.Claude, SignInId = "out" },
            new() { Id = "unknown", Provider = ProviderKind.Claude, SignInId = "unknown" },
            new() { Id = "outdated", Provider = ProviderKind.Codex, SignInId = "in" },
            new() { Id = "local", Provider = ProviderKind.Local },
            new() { Id = "images" },
        ];

        EngineReadiness first = await desk.Check("registration", engines);
        await desk.Check("registration", engines);

        Assert.Equal(["missing", "signed-out", "outdated", "local"], first.Unready);
        Assert.Equal(["outdated", "local"], first.Outdated);
        Assert.Equal(6, asked.Count);

        desk.Doubt();
        await desk.Check("registration", engines);
        Assert.Equal(12, asked.Count);
    }

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, false, true, false)]
    public async Task AToolIsInstalledWhereItIsMissingOrTooOld(bool isInstalled, bool isOutdated, bool isInstalling, bool installs)
    {
        List<ProviderAction> steps = [];
        worker.Setup(item => item.Send(It.IsAny<IRequest<ProviderState>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<ProviderState>, CancellationToken>((request, _) => steps.Add(((RunProviderAction)request).Action))
            .ReturnsAsync(new ProviderState { Provider = ProviderKind.Codex, IsInstalled = isInstalled, IsOutdated = isOutdated, IsInstalling = isInstalling });

        await new EngineDesk(worker.Object, accounts.Object, servers.Object, Mock.Of<IWorkerFeed>(), Mock.Of<IImageRelay>(), TextWriter.Null).Install(
            new() { Id = "job", Kind = RunnerJobKind.Install, SuiteId = "", ProductId = "", ProductFolder = "", CopyKey = "", Provider = "codex" });

        Assert.Equal(installs ? [ProviderAction.Check, ProviderAction.Install] : [ProviderAction.Check], steps);
    }

    [Theory]
    [InlineData("engine", null, "kept")]
    [InlineData("engine", "typed", "typed")]
    [InlineData(null, "typed", "typed")]
    public async Task ImageModelsAreListedWithTheKeyJustTypedOrElseTheOneKept(string? engine, string? typed, string used)
    {
        accounts.Setup(item => item.Find("registration", "engine", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret { ApiKey = "kept" });
        List<string?> keys = [];
        worker.Setup(item => item.Send(It.IsAny<IRequest<ModelList>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IRequest<ModelList> request, CancellationToken _) =>
            {
                keys.Add(((ListImageServiceModels)request).ApiKey);
                return new ModelList();
            });
        EngineDesk desk = new(worker.Object, accounts.Object, servers.Object, Mock.Of<IWorkerFeed>(), Mock.Of<IImageRelay>(), TextWriter.Null);

        await desk.Answer("registration", new Mock<IDevClient>().Object, new()
        {
            Id = "question",
            Kind = RunnerQueryKind.ImageModels,
            Place = "Desk",
            Provider = ProviderKind.Codex,
            EngineId = engine,
            ApiKey = typed,
            ImageService = new(),
        });

        Assert.Equal(used, Assert.Single(keys));
    }

    [Fact]
    public async Task AQuestionThatWaitsForALocalModelSaysSoBeforeItsAnswer()
    {
        accounts.Setup(item => item.Find("registration", "engine", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret());
        TaskCompletionSource told = new(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.Setup(item => item.Send(It.IsAny<IRequest<EngineAnswer>>(), It.IsAny<CancellationToken>())).Returns(async () =>
        {
            await told.Task.WaitAsync(TimeSpan.FromSeconds(10));
            return new EngineAnswer { Text = "This one." };
        });
        ScriptedFeed feed = new(
            new() { Number = 1, JobId = "question", Kind = WorkerEventKind.Queued, Text = "Waiting for the local model" },
            new() { Number = 2, JobId = "question", Kind = WorkerEventKind.Started });
        List<ReportAnswer> sent = [];
        Mock<IDevClient> client = new();
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>()))
            .Callback<IRequest<Done>, CancellationToken>((request, _) =>
            {
                sent.Add((ReportAnswer)request);
                if (sent.Count == 2)
                {
                    told.SetResult();
                }
            })
            .ReturnsAsync(new Done());

        await new EngineDesk(worker.Object, accounts.Object, servers.Object, feed, Mock.Of<IImageRelay>(), TextWriter.Null).Answer(
            "registration",
            client.Object,
            new() { Id = "question", Kind = RunnerQueryKind.Ask, Place = "Desk", Provider = ProviderKind.Local, EngineId = "engine", Prompt = "Which?" });

        Assert.Equal(["Waiting for the local model", "", null], sent.Select(answer => answer.Activity));
        Assert.Equal("This one.", sent[^1].Text);
    }

    [Fact]
    public async Task ASignInThatCannotBeCheckedIsLeftToTheWork()
    {
        worker.Setup(item => item.Send(It.IsAny<IRequest<ProviderState>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("No worker."));
        using StringWriter log = new();
        EngineDesk desk = new(worker.Object, accounts.Object, servers.Object, Mock.Of<IWorkerFeed>(), Mock.Of<IImageRelay>(), log);

        EngineReadiness readiness = await desk.Check("registration", [new() { Id = "one", Provider = ProviderKind.Codex, SignInId = "in" }]);

        Assert.Empty(readiness.Unready);
        Assert.Contains("No worker.", log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALocalEngineWhoseServerHasACommandIsStartableAndItsModelsAreListedWithIt()
    {
        servers.Setup(item => item.Find("http://localhost:11434", It.IsAny<CancellationToken>())).ReturnsAsync("ollama serve");
        List<object> sent = [];
        worker.Setup(item => item.Send(It.IsAny<IRequest<ProviderState>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ProviderState { Provider = ProviderKind.Local, IsInstalled = true });
        worker.Setup(item => item.Send(It.IsAny<IRequest<ModelList>>(), It.IsAny<CancellationToken>())).Callback<IRequest<ModelList>, CancellationToken>((request, _) => sent.Add(request)).ReturnsAsync(new ModelList());
        EngineDesk desk = new(worker.Object, accounts.Object, servers.Object, Mock.Of<IWorkerFeed>(), Mock.Of<IImageRelay>(), TextWriter.Null);

        EngineReadiness readiness = await desk.Check("registration", [new() { Id = "with", Provider = ProviderKind.Local, Server = "http://localhost:11434" }, new() { Id = "without", Provider = ProviderKind.Local, Server = "http://localhost:1" }]);
        await desk.Answer("registration", Mock.Of<IDevClient>(), new() { Id = "one", Kind = RunnerQueryKind.Models, Place = "Desk", Provider = ProviderKind.Local, Server = "http://localhost:11434" });
        await desk.Answer("registration", Mock.Of<IDevClient>(), new() { Id = "two", Kind = RunnerQueryKind.Models, Place = "Desk", Provider = ProviderKind.Claude, Server = "http://localhost:11434", Address = "https://router.example" });

        Assert.Equal(["with"], readiness.Startable);
        Assert.Equal([("ollama serve", null), (null, "https://router.example")], sent.Cast<ListProviderModels>().Select(request => (request.ServerCommand, request.Address)));
    }

    [Fact]
    public async Task TheServicesOfALoginAreListed()
    {
        ReportAnswer? told = null;
        accounts.Setup(item => item.Find("registration", "engine", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret());
        Mock<IDevClient> client = new();
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>())).Callback<IRequest<Done>, CancellationToken>((request, _) => told = (ReportAnswer)request).ReturnsAsync(new Done());
        worker.Setup(item => item.Send(It.Is<IRequest<ConnectorList>>(request => ((ListConnectors)request).SignIn == "in"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConnectorList { Connectors = [new() { Id = "mail", Name = "Mail" }] });

        await new EngineDesk(worker.Object, accounts.Object, servers.Object, Mock.Of<IWorkerFeed>(), Mock.Of<IImageRelay>(), TextWriter.Null).Answer(
            "registration",
            client.Object,
            new() { Id = "question", Kind = RunnerQueryKind.Connectors, Place = "Desk", Provider = ProviderKind.Claude, EngineId = "engine", SignInId = "in" });

        Assert.Equal("mail", Assert.Single(told!.Connectors!.Connectors).Id);
    }
}
