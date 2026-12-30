namespace Markwardt.Portal.Dev.Tests;

/// <summary>Which engines of a registration cannot work for want of a key or a sign-in.</summary>
public sealed class EngineDeskTests
{
    private readonly Mock<ILocalWorker> worker = new();

    private readonly Mock<IAccountStore> accounts = new();

    [Fact]
    public async Task AnEngineWithoutItsKeyOrSignInIsUnreadyAndASignInIsAskedAboutOnce()
    {
        accounts.Setup(item => item.Find("registration", "kept", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret { ApiKey = "key" });
        accounts.Setup(item => item.Find("registration", "missing", It.IsAny<CancellationToken>())).ReturnsAsync(new EngineSecret());
        worker.Setup(item => item.Send(It.IsAny<IRequest<ProviderList>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IRequest<ProviderList> request, CancellationToken _) => new ProviderList
            {
                Providers = [new() { Provider = ProviderKind.Claude, IsSignedIn = ((RunProviderAction)request).SignIn == "in" }],
            });
        EngineDesk desk = new(worker.Object, accounts.Object, TextWriter.Null);
        RunnerAccount[] engines =
        [
            new() { Id = "kept", Provider = ProviderKind.Claude, UsesKey = true },
            new() { Id = "missing", Provider = ProviderKind.Claude, UsesKey = true },
            new() { Id = "signed-in", Provider = ProviderKind.Claude, SignInId = "in" },
            new() { Id = "signed-out", Provider = ProviderKind.Claude, SignInId = "out" },
            new() { Id = "local", Provider = ProviderKind.Local },
        ];

        IReadOnlyList<string> first = await desk.Unready("registration", engines);
        IReadOnlyList<string> second = await desk.Unready("registration", engines);

        Assert.Equal(["missing", "signed-out"], first);
        Assert.Equal(first, second);
        worker.Verify(item => item.Send(It.IsAny<IRequest<ProviderList>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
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
        EngineDesk desk = new(worker.Object, accounts.Object, TextWriter.Null);

        await desk.Answer("registration", new Mock<IDevClient>().Object, new()
        {
            Id = "question",
            Kind = RunnerQueryKind.ImageModels,
            Place = "Desk",
            Provider = ProviderKind.Codex,
            EngineId = engine,
            ApiKey = typed,
            Image = new() { Id = "1", Prompt = "" },
        });

        Assert.Equal(used, Assert.Single(keys));
    }

    [Fact]
    public async Task ASignInThatCannotBeCheckedIsLeftToTheWork()
    {
        worker.Setup(item => item.Send(It.IsAny<IRequest<ProviderList>>(), It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("No worker."));
        using StringWriter log = new();
        EngineDesk desk = new(worker.Object, accounts.Object, log);

        IReadOnlyList<string> unready = await desk.Unready("registration", [new() { Id = "one", Provider = ProviderKind.Codex, SignInId = "in" }]);

        Assert.Empty(unready);
        Assert.Contains("No worker.", log.ToString(), StringComparison.Ordinal);
    }
}
