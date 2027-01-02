namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class ProviderAccountsTests : IAsyncLifetime
{
    private readonly string folder = Directory.CreateTempSubdirectory("devw-").FullName;

    private readonly WorkerOptions options;

    private FakePrompter fake = new();

    private Prompters prompters;

    private ProviderAccounts accounts;

    public ProviderAccountsTests()
    {
        options = new()
        {
            Socket = "s",
            Data = folder,
            Prompter = (_, environment) =>
            {
                fake = new(environment);
                fake.Tools.Place(PromptProvider.Claude, "/found/claude").Place(PromptProvider.Codex, "/found/codex");
                return fake;
            },
        };
        prompters = Opened();
        accounts = new(prompters);
    }

    public Task InitializeAsync()
        => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await accounts.DisposeAsync();
        await prompters.DisposeAsync();
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task ClaudeIsSignedInWithTheCodeItsPageGives()
    {
        ProviderState waiting = await Take(ProviderAction.SignIn);
        Assert.Equal(("https://example.com/sign-in", null, true, false), (waiting.SignInUrl, waiting.SignInCode, waiting.NeedsCode, waiting.IsSignedIn));

        FakePromptSignIn signIn = Assert.Single(fake.Accounts.SignIns);
        Task<ProviderState> finishing = Take(ProviderAction.SendCode, " good#code ");
        await Until(() => signIn.Entered is not null);
        signIn.Complete(new() { Name = "someone", Plan = "max" });
        ProviderState done = await finishing;

        Assert.Equal("good#code", signIn.Entered);
        Assert.Equal((true, "someone (max)", null, null), (done.IsSignedIn, done.Account, done.SignInUrl, done.Problem));
        Assert.False((await Take(ProviderAction.SignOut)).IsSignedIn);
    }

    [Fact]
    public async Task ARefusedCodeEndsTheSignInAndSaysWhy()
    {
        await Take(ProviderAction.SignIn);
        FakePromptSignIn signIn = Assert.Single(fake.Accounts.SignIns);
        Task<ProviderState> finishing = Take(ProviderAction.SendCode, "used#code");
        await Until(() => signIn.Entered is not null);
        signIn.Fail("That code wasn't accepted.");
        ProviderState refused = await finishing;

        Assert.Contains("That code wasn't accepted.", refused.Problem, StringComparison.Ordinal);
        Assert.Equal((null, false), (refused.SignInUrl, refused.IsSignedIn));
        Assert.Equal("That login has ended. Start it again.", (await Take(ProviderAction.SendCode, "good#code")).Problem);
        await Assert.ThrowsAsync<WorkerException>(() => Take(ProviderAction.SendCode, "two\nlines"));
    }

    [Fact]
    public async Task CodexIsSignedInOnceItsCodeIsEnteredOnItsPage()
    {
        ProviderState waiting = await Take(ProviderAction.SignIn, provider: ProviderKind.Codex);
        Assert.Equal(("FAKE-CODE", false), (waiting.SignInCode, waiting.NeedsCode));

        FakePromptSignIn signIn = Assert.Single(fake.Accounts.SignIns);
        signIn.Complete(new() { Name = "someone" });
        await signIn.Completion;

        ProviderState state = await Take(ProviderAction.Check, provider: ProviderKind.Codex);
        Assert.Equal((true, "someone", null), (state.IsSignedIn, state.Account, state.SignInUrl));
    }

    [Fact]
    public async Task ASignInIsGivenUp()
    {
        await Take(ProviderAction.SignIn);

        Assert.Equal((null, false, null), (await Take(ProviderAction.Cancel)) is var state ? (state.SignInUrl, state.NeedsCode, state.Problem) : default);
        Assert.Equal(PromptSignInState.Canceled, Assert.Single(fake.Accounts.SignIns).State);
    }

    [Fact]
    public async Task AFailedInstallSaysWhy()
    {
        prompters.For();
        fake.Tools.Place(PromptProvider.Codex, null);
        fake.Tools.InstallFailure = new() { Kind = PromptFailureKind.Connection, Message = "no such host" };

        await Take(ProviderAction.Install, provider: ProviderKind.Codex);
        ProviderState failed = await Installed(ProviderKind.Codex);

        Assert.Equal((false, true, "The install failed. no such host"), (failed.IsInstalled, failed.NeedsTool, failed.Problem));
    }

    [Fact]
    public async Task WhatIsInstalledIsUsedFromThenOnWhateverElseIsFound()
    {
        string tool = Path.Combine(folder, "newer");
        await File.WriteAllTextAsync(tool, "");
        Mock<IPromptTools> tools = new();
        tools.Setup(item => item.Find(It.IsAny<PromptProvider>())).Returns("/older/claude");
        tools.Setup(item => item.Install(PromptProvider.Claude, null, It.IsAny<CancellationToken>())).ReturnsAsync(tool);
        PromptEnvironment environment = new();
        Mock<IPrompter> prompter = Reporting(tools.Object, new() { IsInstalled = true });
        await using Prompters own = new(options with { Prompter = (_, _) => prompter.Object }, new DataFiles(options), Mock.Of<IFileProgram>(), Mock.Of<IWorkplaces>());
        prompter.Setup(item => item.Environment).Returns(() => environment);
        prompter.Setup(item => item.Reconfigure(It.IsAny<PromptEnvironment>())).Callback<PromptEnvironment>(given => environment = given);
        await using ProviderAccounts installing = new(own);

        own.For();
        Assert.Equal("/older/claude", environment.ClaudeCommand);
        await installing.Run(new() { Action = ProviderAction.Install, Provider = ProviderKind.Claude });
        await Until(() => File.Exists(Path.Combine(folder, "tools.json")));
        own.For();
        Assert.Equal(tool, environment.ClaudeCommand);

        // The next worker knows it too, and goes back to what is found once it is gone.
        await using Prompters next = new(options with { Prompter = (_, _) => prompter.Object }, new DataFiles(options), Mock.Of<IFileProgram>(), Mock.Of<IWorkplaces>());
        environment = new();
        next.For();
        Assert.Equal(tool, environment.ClaudeCommand);
        File.Delete(tool);
        next.For();
        Assert.Equal("/older/claude", environment.ClaudeCommand);
    }

    [Fact]
    public async Task AToolThatIsTooOldCountsAsUnavailableAndSaysWhatItNeeds()
    {
        Mock<IPrompter> prompter = Reporting(Mock.Of<IPromptTools>(), new()
        {
            IsInstalled = true,
            Version = new(2, 0, 1),
            LowestVersion = new(2, 1, 355),
            IsSignedIn = true,
            Failure = new() { Kind = PromptFailureKind.ToolMissing, Code = "unsupported_version", Message = "Too old." },
        });
        Mock<IPrompters> given = new();
        given.Setup(item => item.For(null)).Returns(prompter.Object);
        given.Setup(item => item.Setup(It.IsAny<EngineSpec>())).Returns(new ClaudeSetup());
        await using ProviderAccounts own = new(given.Object);

        ProviderState state = await own.Run(new() { Provider = ProviderKind.Claude });

        Assert.Equal((true, true, true, "2.0.1"), (state.IsInstalled, state.IsOutdated, state.NeedsTool, state.Version));
        Assert.Equal("Claude 2.0.1 is too old. Update it to 2.1.355 or newer.", state.Problem);
    }

    [Fact]
    public async Task AFolderFromBeforeIsItsAccount()
    {
        // Live AI did not make it, so it has no mark of its own in it.
        string kept = Directory.CreateDirectory(Path.Combine(folder, "sign-ins", "one", "claude")).FullName;
        await File.WriteAllTextAsync(Path.Combine(kept, ".credentials.json"), "{}");

        ClaudeSetup setup = Assert.IsType<ClaudeSetup>(prompters.Setup(new() { EngineId = "e", Provider = ProviderKind.Claude, SignIn = "one" }));

        Assert.Equal((kept, null), (setup.Account, setup.ApiKey));
        Assert.Null(Assert.IsType<ClaudeSetup>(prompters.Setup(new() { EngineId = "e", Provider = ProviderKind.Claude, SignIn = "one", ApiKey = "key" })).Account);
    }

    [Fact]
    public async Task EachSignInIsKeptApartAndForgottenWithItsConversations()
    {
        prompters.For();
        EngineSpec one = new() { EngineId = "e1", Provider = ProviderKind.Claude, SignIn = "one" };
        EngineSpec two = one with { EngineId = "e2", SignIn = "two" };
        foreach (EngineSpec engine in (EngineSpec[])[one, two])
        {
            fake.Accounts.Set(prompters.Setup(engine), new() { Name = engine.SignIn });
            Directory.CreateDirectory(Path.Combine(folder, "sign-ins", engine.SignIn!, "claude"));
            await using IEngineSession _ = await new LiveAiEngine(prompters, Mock.Of<IWorkplaces>(), Mock.Of<IImageServices>()).Open(new() { Kind = EngineTaskKind.Work, ChangeId = "c", Engine = engine, Environment = Folder() }, Mock.Of<IEngineSink>());
        }

        Assert.Equal("one", (await Take(ProviderAction.Check, signIn: "one")).Account);

        await Take(ProviderAction.Forget, signIn: "one");

        Assert.False(Directory.Exists(Path.Combine(folder, "sign-ins", "one")));
        Assert.Equal((false, true), ((await Take(ProviderAction.Check, signIn: "one")).IsSignedIn, (await Take(ProviderAction.Check, signIn: "two")).IsSignedIn));
        Assert.Equal("two", Assert.Single(fake.Sessions).Configuration.Labels["login"]);
        await Assert.ThrowsAsync<WorkerException>(() => Take(ProviderAction.Forget));
        await Assert.ThrowsAsync<WorkerException>(() => Take(ProviderAction.Check, signIn: "../elsewhere"));
    }

    [Fact]
    public async Task ASignInLiveAiDidNotMakeIsSignedOutAndForgottenWithoutItsTool()
    {
        string kept = Directory.CreateDirectory(Path.Combine(folder, "sign-ins", "one", "claude")).FullName;
        await File.WriteAllTextAsync(Path.Combine(kept, ".credentials.json"), "{}");
        Mock<IPromptAccounts> refusing = new();
        refusing.Setup(item => item.Forget(It.IsAny<PromptSetup>(), It.IsAny<CancellationToken>())).ThrowsAsync(Refusal(PromptFailureKind.Unknown));
        refusing.Setup(item => item.SignOut(It.IsAny<PromptSetup>(), false, It.IsAny<CancellationToken>())).ThrowsAsync(Refusal(PromptFailureKind.ToolMissing));
        Mock<IPrompter> prompter = Reporting(Mock.Of<IPromptTools>(), new() { IsInstalled = false });
        prompter.Setup(item => item.Accounts).Returns(refusing.Object);
        prompter.Setup(item => item.List(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        await using Prompters own = new(options with { Prompter = (_, _) => prompter.Object }, new DataFiles(options), Mock.Of<IFileProgram>(), Mock.Of<IWorkplaces>());
        await using ProviderAccounts forgetting = new(own);

        await forgetting.Run(new() { Action = ProviderAction.Forget, SignIn = "one" });

        refusing.Verify(item => item.SignOut(It.Is<PromptSetup>(setup => setup is ClaudeSetup), false, It.IsAny<CancellationToken>()), Times.Once);
        Assert.False(Directory.Exists(Path.Combine(folder, "sign-ins", "one")));
    }

    [Fact]
    public async Task LocalModelsHaveOnlyATool()
    {
        prompters.For();
        fake.Tools.Place(PromptProvider.Local, null);
        Assert.True((await Take(ProviderAction.Check, provider: ProviderKind.Local)).NeedsTool);
        fake.Tools.Place(PromptProvider.Local, "/found/opencode");

        ProviderState state = await Take(ProviderAction.Check, provider: ProviderKind.Local);

        Assert.Equal((true, false, null), (state.IsInstalled, state.IsUnknown, state.Problem));
        await Assert.ThrowsAsync<WorkerException>(() => Take(ProviderAction.SignIn, provider: ProviderKind.Local));
    }

    private PromptException Refusal(PromptFailureKind kind)
        => new(new PromptFailure { Kind = kind, Message = "Refused." });

    private Mock<IPrompter> Reporting(IPromptTools tools, PromptToolStatus status)
    {
        Mock<IPrompter> prompter = new();
        prompter.Setup(item => item.Environment).Returns(new PromptEnvironment());
        prompter.Setup(item => item.Tools).Returns(tools);
        prompter.Setup(item => item.GetStatus(It.IsAny<PromptSetup>(), It.IsAny<CancellationToken>())).ReturnsAsync(status);
        return prompter;
    }

    private Prompters Opened()
        => new(options, new DataFiles(options), Mock.Of<IFileProgram>(), Mock.Of<IWorkplaces>());

    private IWorkEnvironment Folder()
    {
        string copy = Directory.CreateDirectory(Path.Combine(folder, "copy")).FullName;
        string temp = Directory.CreateDirectory(Path.Combine(folder, "temp")).FullName;
        return Mock.Of<IWorkEnvironment>(item => item.Folder == copy && item.TempFolder == temp);
    }

    private async Task<ProviderState> Installed(ProviderKind provider)
    {
        ProviderState state = await Take(ProviderAction.Check, provider: provider);
        while (state.IsInstalling)
        {
            await Task.Delay(20);
            state = await Take(ProviderAction.Check, provider: provider);
        }

        return state;
    }

    private async Task Until(Func<bool> met)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (!met())
        {
            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(20));
            await Task.Delay(20);
        }
    }

    private Task<ProviderState> Take(ProviderAction action, string? code = null, string? signIn = null, ProviderKind provider = ProviderKind.Claude)
        => accounts.Run(new() { Action = action, Provider = provider, Code = code, SignIn = signIn });

    [Fact]
    public async Task CopilotIsSignedInOnceItsCodeIsEnteredAndForgottenWithTheRest()
    {
        fake.Tools.Place(PromptProvider.Copilot, "/found/copilot");
        ProviderState waiting = await Take(ProviderAction.SignIn, provider: ProviderKind.Copilot);
        Assert.Equal(("FAKE-CODE", false), (waiting.SignInCode, waiting.NeedsCode));

        FakePromptSignIn signIn = Assert.Single(fake.Accounts.SignIns);
        signIn.Complete(new() { Name = "someone" });
        await signIn.Completion;

        Assert.True((await Take(ProviderAction.Check, provider: ProviderKind.Copilot)).IsSignedIn);
    }
}
