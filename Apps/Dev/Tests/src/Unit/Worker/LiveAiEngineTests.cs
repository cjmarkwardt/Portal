namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>What Live AI is given for each kind of work, which conversation goes on, and where it starts what it runs.</summary>
public sealed class LiveAiEngineTests : IAsyncLifetime
{
    private readonly string folder = Directory.CreateTempSubdirectory("devw-").FullName;

    private readonly List<FakePrompter> made = [];

    private readonly List<FakePromptSession> sessions = [];

    private readonly Mock<IFileProgram> program = new();

    private readonly Mock<IEngineSink> sink = new();

    private readonly Workplaces places;

    private readonly Prompters prompters;

    private readonly LiveAiEngine engine;

    private Action<FakePromptSession> script;

    public LiveAiEngineTests()
    {
        script = session => session.ReplyWith(_ => [new PromptMessageEvent { Text = """{"end":"done","summary":"Done it."}""" }]);
        WorkerOptions options = new()
        {
            Socket = "s",
            Data = folder,
            Prompter = (_, environment) =>
            {
                FakePrompter prompter = new(environment)
                {
                    OnCreate = session =>
                    {
                        sessions.Add(session);
                        script(session);
                    },
                };
                prompter.Tools.Place(PromptProvider.Claude, "/found/claude").Place(PromptProvider.Codex, "/found/codex").Place(PromptProvider.Copilot, "/found/copilot");
                made.Add(prompter);
                return prompter;
            },
        };
        program.Setup(item => item.Command).Returns("the program");
        places = new(program.Object);
        prompters = new(options, new DataFiles(options), program.Object, places);
        engine = new(prompters, places, new ImageServices(prompters, options));
    }

    public Task InitializeAsync()
        => System.Threading.Tasks.Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await prompters.DisposeAsync();
        Directory.Delete(folder, true);
    }

    [Theory]
    [InlineData("Work", true, true)]
    [InlineData("Chat", false, true)]
    [InlineData("Help", false, true)]
    [InlineData("Question", false, false)]
    public async Task OnlyWorkWritesRunsCommandsAndMakesImagesAndNothingHandsWorkOn(string kind, bool works, bool web)
    {
        EngineTask task = Task(kind: Enum.Parse<EngineTaskKind>(kind), environment: Environment().Object) with { Images = new() { Service = new(), MayEdit = true } };
        if (works)
        {
            await using IEngineSession _ = await engine.Open(task, sink.Object);
        }
        else
        {
            await engine.Ask(task, "Which?");
        }

        FakePromptSession session = Assert.Single(sessions);
        IPromptSessionConfiguration given = session.Configuration;
        Assert.Equal((works, works, web), (given.IsShellAllowed, given.IsWorkspaceWriteAllowed, given.IsWebAllowed));
        Assert.Equal((false, works, works, PromptDelegation.Off), (given.IsSystemAccessAllowed, given.IsImageGenerationAllowed, given.IsImageEditingAllowed, given.Delegation));
        Assert.Equal(works, session.Transient.ImageGeneration is CustomImageSetup);
        Assert.Equal(works ? Temp : null, session.Transient.TempFolder);
    }

    [Theory]
    [InlineData(false, 0, PromptDelegation.Off)]
    [InlineData(false, 2, PromptDelegation.ChoicesOnly)]
    [InlineData(true, 0, PromptDelegation.Open)]
    [InlineData(true, 2, PromptDelegation.Open)]
    public async Task WorkHasTheHelpersItIsGiven(bool helpsItself, int count, PromptDelegation expected)
    {
        HelperSpec[] helpers =
        [
            new() { Name = "Reviewer", Purpose = "Reviews", Engine = new() { EngineId = "second", Provider = ProviderKind.Codex, ApiKey = "other key", Model = "gpt 5", Effort = "low" } },
            new() { Name = "Local", Purpose = "Searches", Engine = Local("third") with { IsOnePromptAtATime = true } },
        ];

        await using IEngineSession _ = await engine.Open(Task() with { Helpers = helpers[..count], HelpsItself = helpsItself }, sink.Object);

        IPromptSessionConfiguration given = Assert.Single(sessions).Configuration;
        Assert.Equal((expected, count), (given.Delegation, given.Helpers.Count));
        Assert.Equal(count > 0 ? 1 : int.MaxValue, Assert.Single(made).Environment.LocalPrompts);
        if (count > 0)
        {
            Assert.Equal(("Reviewer", "Reviews", "other key", PromptModelTarget.Named("gpt", "5"), PromptEffortTarget.Named("low")), (given.Helpers[0].Name, given.Helpers[0].Description, (given.Helpers[0].Setup as CodexSetup)?.ApiKey, given.Helpers[0].Model, given.Helpers[0].Effort));
            Assert.Equal("gemma", (given.Helpers[1].Setup as LocalSetup)?.Model);
        }
    }

    [Fact]
    public async Task AConversationThatGoesOnKeepsNoHelperOfBefore()
    {
        HelperSpec helper = new() { Name = "Reviewer", Purpose = "Reviews", Engine = new() { EngineId = "second", Provider = ProviderKind.Codex } };
        await Work(Task() with { Helpers = [helper], HelpsItself = true });
        await using IEngineSession _ = await engine.Open(Task(), sink.Object);

        IPromptSessionConfiguration given = Assert.Single(made[0].Sessions, session => !session.IsDisposed).Configuration;
        Assert.Equal((PromptDelegation.Off, 0), (given.Delegation, given.Helpers.Count));
    }

    [Fact]
    public async Task AnAnswerCountsItsOwnHelpersAndTellsTheOthersApart()
    {
        PromptHelperEvent Told(string? name, long tokens)
            => new() { Id = "run", Helper = name, Provider = PromptProvider.Codex, Happened = new PromptUsageEvent { Usage = new() { OutputTokens = tokens } } };
        script = session => session.Reply(new PromptUsageEvent { Usage = new() { OutputTokens = 3 } }, Told(null, 20), Told("Reviewer", 500), new PromptMessageEvent { Text = "So it is." });
        HelperSpec helper = new() { Name = "Reviewer", Purpose = "Reviews", Engine = new() { EngineId = "second", Provider = ProviderKind.Codex } };

        EngineAnswer answer = await engine.Ask(Task(kind: EngineTaskKind.Chat) with { Helpers = [helper], HelpsItself = true }, "Is it?");

        Assert.Equal(("So it is.", 23), (answer.Text, answer.Tokens));
        Assert.Equal(("Reviewer", 500), (Assert.Single(answer.HelperUses).Name, answer.HelperUses[0].Tokens));
    }

    [Fact]
    public async Task AConversationThatGoesOnHasTheImageEngineItsAgentHasNow()
    {
        await Work(Task(environment: Environment().Object) with { Images = new() { Service = new(), MayEdit = true } });
        await Work(Task(environment: Environment().Object) with { Images = new() { Service = new() { FastModel = "gpt-image-2", StrongModel = "gpt-image-2" } } });

        FakePromptSession session = Assert.Single(Assert.Single(made).Sessions);
        Assert.Equal((true, false), (session.Configuration.IsImageGenerationAllowed, session.Configuration.IsImageEditingAllowed));
        Assert.False(Assert.IsType<CustomImageSetup>(session.Transient.ImageGeneration).Generator.Features.HasFlag(PromptImageFeatures.Transparency));

        await Work(Task(environment: Environment().Object));

        Assert.False(Assert.Single(Assert.Single(made).Sessions).Configuration.IsImageGenerationAllowed);
    }

    [Fact]
    public async Task TheIntervalAndTheConfirmationAreThoseOfTheLatestWork()
    {
        EngineTask task = Task();
        await Work(task with { StatusInterval = TimeSpan.FromMinutes(25), ConfirmsPrompts = true });
        IPromptSessionConfiguration given = Assert.Single(sessions).Configuration;
        Assert.Equal((TimeSpan.FromMinutes(25), true), (given.StatusInterval, given.IsReceiptConfirmed));

        await Work(task);

        given = Assert.Single(Assert.Single(made).Sessions).Configuration;
        Assert.Equal((null, false), (given.StatusInterval, given.IsReceiptConfirmed));
    }

    [Fact]
    public async Task AChangeKeepsTheConversationOfEachEngineItGoesTo()
    {
        await Work(Task());
        await Work(Task());
        await Work(Task(new() { EngineId = "other", Provider = ProviderKind.Claude }));
        await Work(Task(change: "elsewhere"));

        Assert.Equal(3, Assert.Single(made).Sessions.Count);

        await engine.Forget("change");

        Assert.Equal("elsewhere", Assert.Single(made[0].Sessions).Configuration.Labels["change"]);
    }

    [Fact]
    public async Task ALocalEngineGoesOnWithItsConversationOnTheModelItHasNow()
    {
        await Work(Task(Local("one")));
        await Work(Task(Local("one") with { Model = "other" }));

        LocalSetup setup = Assert.IsType<LocalSetup>(Assert.Single(Assert.Single(made).Sessions).Setup);
        Assert.Equal(("other", new Uri("http://localhost:11434/v1")), (setup.Model, setup.Server));
    }

    [Fact]
    public async Task ANewConversationIsToldWhatWasSaidBeforeAndOneThatGoesOnOnlyWhatItMissed()
    {
        EngineTask task = Task() with { History = "We sorted it.", Missed = "Another AI renamed it.", Notes = ["There is a file."] };
        await Work(task);
        await Work(task);

        IReadOnlyList<FakePrompt> prompts = Assert.Single(Assert.Single(made).Sessions).Prompts;
        Assert.Equal(["What was said before:\nWe sorted it.", "There is a file."], prompts[0].Notes);
        Assert.Contains("Another AI renamed it.", prompts[1].Notes[0], StringComparison.Ordinal);
        Assert.DoesNotContain(prompts[1].Notes, note => note.Contains("We sorted it.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AConversationThatIsGoneIsBegunAnewFromTheRecord()
    {
        await Work(Task());
        await made[0].Delete(sessions[0].Id);

        await Work(Task() with { History = "We sorted it." });

        Assert.Equal(["What was said before:\nWe sorted it."], Assert.Single(sessions[1].Prompts).Notes);
    }

    [Fact]
    public async Task AQuestionIsCountedOnceFromItsAnswerAndNothingOfItIsKept()
    {
        script = session => session.Reply(new PromptUsageEvent { Usage = new() { InputTokens = 3, OutputTokens = 4 } }, new PromptMessageEvent { Text = "This one." });

        EngineAnswer answer = await engine.Ask(Task(kind: EngineTaskKind.Question), "Which?");

        Assert.Equal(("This one.", null, 7L), (answer.Text, answer.Problem, answer.Tokens));
        Assert.Empty(Assert.Single(made).Sessions);
    }

    [Theory]
    [InlineData(PromptFailureKind.UsageLimit, true, false, "The text engine is at its usage limit.")]
    [InlineData(PromptFailureKind.Authentication, false, true, "Signed out.")]
    [InlineData(PromptFailureKind.Unknown, false, false, "Signed out.")]
    public async Task AQuestionThatFailsSaysWhyAndStillCountsWhatItUsed(PromptFailureKind kind, bool isLimit, bool isUnavailable, string problem)
    {
        script = session => session.ReplyWith(_ => Failing(kind));

        EngineAnswer answer = await engine.Ask(Task(kind: EngineTaskKind.Question), "Which?");

        Assert.Equal((problem, isLimit, isUnavailable, 5L), (answer.Problem, answer.IsLimit, answer.IsUnavailable, answer.Tokens));
        Assert.Empty(Assert.Single(made).Sessions);
    }

    [Fact]
    public async Task AQuestionGivenUpLeavesNothing()
    {
        script = session => session.Hang();
        using CancellationTokenSource stop = new(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.Ask(Task(kind: EngineTaskKind.Question), "Which?", cancellation: stop.Token));

        Assert.Empty(Assert.Single(made).Sessions);
    }

    [Fact]
    public async Task AnAnswerOfAnotherShapeIsAProblemAndNotTakenForOne()
    {
        script = session => session.ReplyWith(_ => [new PromptMessageEvent { Text = "Sure, here it is." }]);
        AnswerShape shape = new() { Schema = JsonElement.Parse("""{"type":"object","properties":{"title":{"type":"string"}},"required":["title"]}""") };

        EngineAnswer answer = await engine.Ask(Task(kind: EngineTaskKind.Question), "Which?", shape);

        Assert.NotNull(answer.Problem);
        Assert.Equal("", answer.Text);
    }

    [Fact]
    public async Task EnginesHeldToOnePromptShareAPlaceAndOthersDoNot()
    {
        await Work(Task(Local("one"), "first"));
        await Work(Task(Local("two"), "second"));
        await Work(Task(Local("three") with { IsOnePromptAtATime = false }, "third"));

        Assert.Equal([1, int.MaxValue], made.Select(prompter => prompter.Environment.LocalPrompts));
        Assert.Equal([2, 1], made.Select(prompter => prompter.Sessions.Count));
    }

    [Fact]
    public async Task TheFileProgramStartsWhereTheFilesAreAndCommandsOnlyInAnEnvironment()
    {
        using Process inside = new();
        using Process here = new();
        Mock<IWorkEnvironment> environment = Environment();
        environment.Setup(item => item.StartFiles()).Returns(inside);
        environment.Setup(item => item.Start(Folder, "ls", Temp)).Returns(here);
        program.Setup(item => item.Start("/elsewhere", "/its-temp")).Returns(here);

        await using (await engine.Open(Task(environment: environment.Object), sink.Object))
        {
            Assert.Same(inside, places.Start(Command("the program", Folder)));
            Assert.Same(here, places.Start(Command("ls", Folder) with { TempFolder = Temp }));
            Assert.Same(here, places.Start(Command("the program", "/elsewhere") with { TempFolder = "/its-temp" }));
            Assert.Throws<InvalidOperationException>(() => places.Start(Command("ls", "/elsewhere")));
        }

        Assert.Throws<InvalidOperationException>(() => places.Start(Command("ls", Folder)));
    }

    [Fact]
    public async Task ALocalServerThatDoesNotAnswerIsSaidNotTo()
    {
        prompters.For(new() { EngineId = "local", Provider = ProviderKind.Local, IsOnePromptAtATime = true });
        made[0].Models = _ => throw new PromptException(new PromptFailure { Kind = PromptFailureKind.Connection, Message = "Nobody is there." });
        Assert.Equal("The model server does not answer on Desk.", (await engine.Models(new() { Provider = ProviderKind.Local, Place = "Desk" })).Problem);

        made[0].Models = _ => [new() { Id = "gemma", Name = "gemma", Latest = new() { ModelId = "gemma" } }];
        ModelList list = await engine.Models(new() { Provider = ProviderKind.Local, Place = "Desk" });
        Assert.Equal((null, "gemma"), (list.Problem, Assert.Single(list.Models).Name));
    }

    [Theory]
    [InlineData(true, true, null)]
    [InlineData(false, true, "Claude is not logged in on Desk.")]
    [InlineData(true, false, "The models of Claude could not be read on Desk.")]
    public async Task OnlyAListOfASignedInToolItselfIsTrusted(bool isSignedIn, bool isFromTool, string? problem)
    {
        prompters.For();
        made[0].Accounts.Set(new ClaudeSetup(), isSignedIn ? new() { Name = "someone" } : null);
        made[0].IsModelsFromTool = isFromTool;
        made[0].Models = _ => [new() { Id = "opus", Name = "Opus", Latest = new() { ModelId = "opus-5", Number = "5" }, Versions = [new() { ModelId = "opus-5", Number = "5" }, new() { ModelId = "opus-4", Number = "4" }] }];

        ModelList list = await engine.Models(new() { Provider = ProviderKind.Claude, Place = "Desk" });

        Assert.Equal(problem, list.Problem);
        Assert.Equal(problem is null ? ["opus", "opus 5", "opus 4"] : [], list.Models.Select(model => model.Name));
    }

    [Fact]
    public async Task AMissingToolIsSaidToBeMissing()
    {
        prompters.For();
        made[0].Tools.Place(PromptProvider.Codex, null);

        Assert.Equal("Codex is not installed on Desk.", (await engine.Models(new() { Provider = ProviderKind.Codex, Place = "Desk" })).Problem);
    }

    [Fact]
    public async Task UsageIsReadWithoutAPrompt()
    {
        prompters.For();
        made[0].Windows = _ => [new() { Name = "Week", Used = 0.4, ReadAt = DateTimeOffset.UnixEpoch }];

        Assert.Equal(40, Assert.Single((await engine.Usage(new() { EngineId = "engine", Provider = ProviderKind.Claude })).Windows).Percent);
        Assert.Empty((await engine.Usage(new() { EngineId = "engine", Provider = ProviderKind.Claude, ApiKey = "key" })).Windows);
        Assert.Empty(sessions);
    }

    [Fact]
    public void EachProviderIsSetUpWithWhatItTakes()
    {
        EngineSpec spec = new() { EngineId = "e", Provider = ProviderKind.Claude, SignIn = "in", Address = "https://router.example/", Connectors = ["mail"], ContextTokens = 32_768, Server = "http://localhost:1", Model = "gemma" };

        ClaudeSetup claude = Assert.IsType<ClaudeSetup>(prompters.Setup(spec));
        CodexSetup codex = Assert.IsType<CodexSetup>(prompters.Setup(spec with { Provider = ProviderKind.Codex, ApiKey = "key" }));
        CopilotSetup copilot = Assert.IsType<CopilotSetup>(prompters.Setup(spec with { Provider = ProviderKind.Copilot }));
        LocalSetup local = Assert.IsType<LocalSetup>(prompters.Setup(spec with { Provider = ProviderKind.Local }));

        Assert.Equal(new Uri("https://router.example/"), claude.BaseUrl);
        Assert.Equal(["mail"], claude.Connectors);
        Assert.Equal(("key", new Uri("https://router.example/"), null, null), (codex.ApiKey, codex.BaseUrl, codex.Account, codex.Connectors));
        Assert.Equal((null, Path.Combine(prompters.Folder("in"), "copilot")), (copilot.ApiKey, copilot.Account));
        Assert.Equal(PromptCapabilityContexts.All(32_768), local.Contexts);
        Assert.Equal("token", Assert.IsType<CopilotSetup>(prompters.Setup(spec with { Provider = ProviderKind.Copilot, ApiKey = "token" })).ApiKey);
    }

    [Fact]
    public async Task AConversationKeepsNoServicesForLaterWorkWithoutThem()
    {
        EngineSpec spec = new() { EngineId = "engine", Provider = ProviderKind.Claude };
        await Work(Task(spec with { Connectors = ["mail"] }));
        FakePromptSession first = Assert.Single(Assert.Single(made).Sessions);
        Assert.Equal(["mail"], Assert.IsType<ClaudeSetup>(first.Setup).Connectors);

        await Work(Task(spec));

        Assert.Null(Assert.IsType<ClaudeSetup>(Assert.Single(made[0].Sessions).Setup).Connectors);
    }

    [Theory]
    [InlineData(null, null, PromptCapability.Balanced, PromptEffort.High)]
    [InlineData("@strong", "@low", PromptCapability.Strong, PromptEffort.Low)]
    public async Task AGeneralChoiceIsLiveAisAndReplacesWhatTheConversationHad(string? model, string? effort, PromptCapability capability, PromptEffort level)
    {
        EngineSpec spec = new() { EngineId = "engine", Provider = ProviderKind.Claude };
        await Work(Task(spec with { Model = "opus 5", Effort = "low" }));
        sink.Verify(item => item.Runs(It.IsAny<string>()), Times.Never);
        made[0].Resolutions = (_, asked, _) => new() { ModelId = $"id-{asked.Capability}", Name = "shown" };
        made[0].Models = _ => [new() { Id = "family", Name = "Family", Latest = new() { ModelId = $"id-{capability}" } }];

        await Work(Task(spec with { Model = model, Effort = effort }));

        IPromptSessionConfiguration given = Assert.Single(made[0].Sessions).Configuration;
        Assert.Equal((PromptModelTarget.Capable(capability), PromptEffortTarget.At(level)), (given.Model, given.Effort));
        sink.Verify(item => item.Runs("family"), Times.Once);
    }

    [Fact]
    public async Task TheModelsSayWhatTheGeneralChoicesComeTo()
    {
        prompters.For();
        made[0].Accounts.Set(new ClaudeSetup(), new() { Name = "someone" });
        made[0].Models = _ => [new() { Id = "opus", Name = "Opus", Latest = new() { ModelId = "opus", Number = "5" }, Versions = [new() { ModelId = "opus-5", Number = "5" }, new() { ModelId = "opus-4", Number = "4" }] }];
        made[0].Resolutions = (_, model, _) => new() { ModelId = model.Capability switch { PromptCapability.Max => "opus", PromptCapability.Strong => "opus-4", _ => "other" }, Name = "shown" };

        ModelList list = await engine.Models(new() { Provider = ProviderKind.Claude });

        Assert.Equal([("@fast", "other"), ("@balanced", "other"), ("@strong", "opus 4"), ("@max", "opus")], list.General.Select(choice => (choice.Key, choice.Value)));
    }

    [Fact]
    public void AModelServerHasItsCommandUntilThatIsGone()
    {
        EngineSpec local = Local("one") with { ServerCommand = "ollama serve" };

        IPrompter prompter = prompters.For(local);
        PromptEnvironment before = prompter.Environment;
        Assert.Equal("ollama serve", before.LocalServerCommands[new("http://localhost:11434/v1")]);
        prompters.For(local);
        Assert.Same(before, prompter.Environment);

        prompters.For(local with { ServerCommand = null });
        Assert.Empty(prompter.Environment.LocalServerCommands);
    }

    [Fact]
    public async Task TheServicesOfAnAccountAreListedOrSaidNotToBe()
    {
        prompters.For();
        made[0].Accounts.Connectors = _ => [new() { Id = "mail", Name = "Mail", IsUsable = false }];
        Assert.Equal(new EngineConnector { Id = "mail", Name = "Mail", IsUsable = false }, Assert.Single((await engine.Connectors(new() { Provider = ProviderKind.Claude })).Connectors));

        made[0].Accounts.Connectors = _ => throw new PromptException(new PromptFailure { Kind = PromptFailureKind.Connection, Message = "No answer." });
        Assert.Equal("The connectors of Codex could not be read on Desk. No answer.", (await engine.Connectors(new() { Provider = ProviderKind.Codex, Place = "Desk" })).Problem);
    }

    [Fact]
    public async Task AWorkerWithoutEnginesDoesNotOpenLiveAi()
    {
        await engine.Forget("change");

        Assert.Empty(made);
    }

    private string Folder => Directory.CreateDirectory(Path.Combine(folder, "copy")).FullName;

    private string Temp => Directory.CreateDirectory(Path.Combine(folder, "passed")).FullName;

    private async Task Work(EngineTask task)
    {
        await using IEngineSession session = await engine.Open(task, sink.Object);
        Assert.Equal(EngineOutcomeKind.Completed, (await session.Run("work", [])).Kind);
    }

    private IEnumerable<PromptEvent> Failing(PromptFailureKind kind)
    {
        yield return new PromptUsageEvent { Usage = new() { OutputTokens = 5 } };
        throw new PromptException(new PromptFailure { Kind = kind, Message = "Signed out." });
    }

    private Mock<IWorkEnvironment> Environment()
    {
        Mock<IWorkEnvironment> environment = new();
        environment.Setup(item => item.Folder).Returns(Folder);
        environment.Setup(item => item.TempFolder).Returns(Temp);
        return environment;
    }

    private EngineSpec Local(string id)
        => new() { EngineId = id, Provider = ProviderKind.Local, Server = "http://localhost:11434", Model = "gemma" };

    private EngineTask Task(EngineSpec? engine = null, string change = "change", EngineTaskKind kind = EngineTaskKind.Work, IWorkEnvironment? environment = null)
        => new() { Kind = kind, ChangeId = change, Engine = engine ?? new() { EngineId = "engine", Provider = ProviderKind.Claude }, Environment = environment ?? Environment().Object };

    private PromptToolCommand Command(string command, string workspace)
        => new() { WorkspaceFolder = workspace, WorkingFolder = workspace, Command = command };
}
