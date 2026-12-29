namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Claude Code, Codex and local models through Live AI, their processes on this computer and their tools confined to the
/// job's environment.
/// </summary>
internal sealed class LiveAiEngine : IEngine, IToolProcessStarter
{
    /// <summary>Gets the usage windows as Dev reports them.</summary>
    /// <param name="windows">Those of Live AI.</param>
    /// <returns>Those of Dev.</returns>
    public static IReadOnlyList<UsageWindow> Windows(IReadOnlyList<PromptWindow> windows)
        => [.. windows.Select(window => new UsageWindow { Name = window.Name, Percent = Math.Round(window.Used * 100, 1), Resets = window.ResetsAt, Length = window.Length })];

    private readonly ConcurrentDictionary<string, IWorkEnvironment> environments = new();

    private readonly WorkerOptions options;

    private readonly IDataFiles files;

    private readonly ISettingsStore settings;

    // Claude Code and Codex keep a sign-in and its conversations in one folder, so each sign-in has a prompter of its own.
    private readonly ConcurrentDictionary<string, IPrompter> prompters = new();

    private readonly ISignInFolders folders;

    private readonly IProviderCli cli;

    private readonly IUsageResets resets;

    /// <summary>Makes the engine.</summary>
    /// <param name="options">How the worker was started.</param>
    /// <param name="files">Keeps which session belongs to which change.</param>
    /// <param name="settings">Says how images are made.</param>
    /// <param name="cli">The providers' tools.</param>
    /// <param name="resets">Says when usage resets.</param>
    /// <param name="folders">Where each sign-in is kept.</param>
    public LiveAiEngine(WorkerOptions options, IDataFiles files, ISettingsStore settings, IProviderCli cli, IUsageResets resets, ISignInFolders folders)
    {
        this.options = options;
        this.files = files;
        this.settings = settings;
        this.cli = cli;
        this.resets = resets;
        this.folders = folders;
        settings.Changed += Reconfigure;
    }

    /// <inheritdoc />
    public async Task<IEngineSession> Open(EngineTask task, IEngineSink sink, CancellationToken cancellation = default)
    {
        bool isQuiet = task.Kind is EngineTaskKind.Title or EngineTaskKind.Highlights or EngineTaskKind.Summary or EngineTaskKind.Question;
        string key = $"sessions/{task.ChangeId.AsId()}/{task.Engine.EngineId.AsId()}.json";
        StoredSession? stored = task.IsAside || task.Kind is EngineTaskKind.Title or EngineTaskKind.Highlights or EngineTaskKind.Question ? null : files.Read<StoredSession>(key);
        string workspace = task.Environment?.Folder ?? stored?.Workspace ?? Path.Combine(options.Data, "scratch", task.ChangeId);
        Directory.CreateDirectory(workspace);
        string setup = Checksum($"{task.Engine.Provider}\n{task.Engine.ApiKey}\n{task.Engine.Server}{(SignIn(task.Engine) is { } own ? $"\n{own}" : "")}");
        IPrompter prompter = Prompter(SignIn(task.Engine));
        IPromptSession? session = null;

        if (stored is not null && stored.Setup == setup)
        {
            try
            {
                if (stored.Workspace != workspace)
                {
                    await prompter.Move(stored.Id, workspace, cancellation);
                }

                session = await prompter.Load(stored.Id, cancellation);
            }
            catch (Exception exception) when (exception is PromptSessionException or DirectoryNotFoundException or ArgumentException or IOException)
            {
                session = null;
            }
        }

        bool isNew = session is null;
        session ??= await prompter.Create(Setup(task.Engine, task.Engine.Model) with { WorkspacePath = workspace }, cancellation);

        // A conversation started only to write something about the work is not kept as the change's conversation.
        bool isTemporary = task.IsAside || task.Kind is EngineTaskKind.Title or EngineTaskKind.Highlights or EngineTaskKind.Question || (task.Kind == EngineTaskKind.Summary && isNew);

        if (isNew && !isTemporary)
        {
            if (stored is not null && stored.Id != session.Id)
            {
                await Prompter(stored.SignIn).Delete(stored.Id, cancellation);
            }

            await files.Write(key, new StoredSession { Id = session.Id, Setup = setup, SignIn = SignIn(task.Engine), Workspace = workspace }, cancellation);
        }

        // Once work goes on in this conversation, one an earlier engine of the change held is behind it: moving back starts anew.
        if (task.Kind == EngineTaskKind.Work)
        {
            await Delete($"sessions/{task.ChangeId}", file => file != key, cancellation);
        }

        Apply(session.Configuration, task, isQuiet, prompter.Environment.ImageGeneration is not null);

        if (task.Environment is not null)
        {
            environments[workspace] = task.Environment;
        }

        return new LiveAiSession(session, sink, isNew ? task.History : null, task.Kind == EngineTaskKind.Summary && !isNew, async () =>
        {
            if (task.Environment is not null)
            {
                environments.TryRemove(workspace, out _);
            }

            if (isTemporary)
            {
                await prompter.Delete(session.Id, CancellationToken.None);
            }
        });
    }

    /// <inheritdoc />
    public async Task<ModelList> Models(ListProviderModels request, CancellationToken cancellation = default)
    {
        ProviderKind provider = request.Provider;
        if (provider == ProviderKind.Local)
        {
            IReadOnlyList<string> names = await LocalSetup.ListModels(request.Server is null ? null : new Uri(request.Server), cancellation);
            return new ModelList
            {
                Models = [.. names.Select(name => new ModelOption { Name = name })],
                Problem = names.Count > 0 ? null : $"No model server with models is found on {request.Place}.",
            };
        }

        string command = cli.Find(provider == ProviderKind.Claude ? "claude" : "codex");
        string? signIn = request.ApiKey is null ? request.SignIn : null;
        if (await cli.Problem(provider, command, request.ApiKey, request.Place, folders.Variables(signIn), cancellation) is { } problem)
        {
            return new ModelList { Problem = problem };
        }

        IReadOnlyList<PromptModelChoice> choices = await Prompter(signIn).ListModels(Setup(new EngineSpec { EngineId = "list", Provider = provider, ApiKey = request.ApiKey }, null), cancellation);

        // Live AI gives a list of its own when Claude cannot be asked, which is told apart by naming no version.
        if (provider == ProviderKind.Claude && choices.All(choice => choice.Versions.All(version => version.Number is null)))
        {
            return new ModelList { Problem = $"The models of Claude could not be read on {request.Place}." };
        }

        List<ModelOption> models = [];

        foreach (PromptModelChoice choice in choices)
        {
            models.Add(new ModelOption { Name = choice.Id, Efforts = choice.Latest.Efforts });
            // The newest is listed here too, so that a model can be kept at it when a newer one comes.
            models.AddRange(choice.Versions.Where(version => version.Number is not null).Select(version => new ModelOption { Name = $"{choice.Id} {version.Number}", Efforts = version.Efforts }));
        }

        return new ModelList { Models = models };
    }

    /// <inheritdoc />
    public async Task<EngineUsage> Usage(EngineSpec engine, CancellationToken cancellation = default)
    {
        if (engine.Provider is not (ProviderKind.Claude or ProviderKind.Codex) || engine.ApiKey is not null)
        {
            return new EngineUsage();
        }

        PromptTestResult result = await Prompter(engine.SignIn).Test(Setup(engine, engine.Model), cancellation);
        IReadOnlyList<UsageWindow> windows = Windows(result.Windows ?? []);
        return new EngineUsage { Windows = engine.Provider == ProviderKind.Claude ? await resets.Fill(windows, folders.Variables(engine.SignIn), cancellation) : windows };
    }

    /// <inheritdoc />
    public async Task Forget(string changeId, CancellationToken cancellation = default)
    {
        await Delete($"sessions/{changeId.AsId()}", _ => true, cancellation);
        files.DeleteFolder($"sessions/{changeId}");
        files.DeleteFolder($"scratch/{changeId}");
    }

    public Process Start(string workspaceFolder, string workingFolder, string command)
        => environments.TryGetValue(Path.TrimEndingDirectorySeparator(workspaceFolder), out IWorkEnvironment? environment)
            ? environment.Start(workingFolder, command)
            : throw new InvalidOperationException("Commands are not available here.");

    /// <inheritdoc />
    public bool Confines(string workspaceFolder)
        => true;

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        settings.Changed -= Reconfigure;
        return ValueTask.CompletedTask;
    }

    private async Task Delete(string folder, Func<string, bool> matches, CancellationToken cancellation)
    {
        foreach (string file in files.List(folder).Where(matches))
        {
            if (files.Read<StoredSession>(file) is { } stored)
            {
                try
                {
                    Directory.CreateDirectory(stored.Workspace);
                    await Prompter(stored.SignIn).Delete(stored.Id, cancellation);
                }
                catch (Exception exception) when (exception is PromptSessionException or IOException or ArgumentException)
                {
                }

                files.Delete(file);
            }
        }
    }

    // A key takes the place of a sign-in.
    private string? SignIn(EngineSpec engine)
        => engine.ApiKey is null && engine.Provider is ProviderKind.Claude or ProviderKind.Codex ? engine.SignIn : null;

    private IPrompter Prompter(string? signIn)
        => prompters.GetOrAdd(signIn ?? string.Empty, _ =>
        {
            IPrompter made = new Prompter(folders.Sessions(signIn));
            Configure(made, signIn);
            return made;
        });

    private void Reconfigure()
    {
        foreach ((string signIn, IPrompter prompter) in prompters)
        {
            Configure(prompter, signIn.Length == 0 ? null : signIn);
        }
    }

    private void Configure(IPrompter prompter, string? signIn)
    {
        WorkerSettings current = settings.Current;
        PromptImageSetup? images = current.ImageService switch
        {
            "openai" when current.ImageKey is not null => new OpenAiImageSetup { ApiKey = current.ImageKey },
            "local" when current.ImageServer is not null && current.ImageModel is not null => new LocalImageSetup { Server = new Uri(current.ImageServer), Models = PromptCapabilityModels.All(current.ImageModel) },
            _ => null
        };
        prompter.Environment = new PromptEnvironment
        {
            ClaudeCommand = cli.Find("claude"),
            CodexCommand = cli.Find("codex"),
            LocalCommand = cli.Find("opencode"),
            ClaudeConfigFolder = folders.Claude(signIn),
            CodexConfigFolder = folders.Codex(signIn),
            ImageGeneration = images,
            ToolProcesses = this
        };
    }

    private string Checksum(string text)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private PromptSetup Setup(EngineSpec engine, string? model)
        => engine.Provider switch
        {
            ProviderKind.Claude => new ClaudeSetup { ApiKey = engine.ApiKey },
            ProviderKind.Codex => new CodexSetup { ApiKey = engine.ApiKey },
            ProviderKind.Local => new LocalSetup { Overrides = new PromptServerSettings { Server = engine.Server is null ? null : new Uri(engine.Server), Models = model is null ? null : PromptCapabilityModels.All(model) } },
            _ => throw new WorkerException("The stand-in engine is only there for tests.")
        };

    private void Apply(IPromptSessionConfiguration configuration, EngineTask task, bool isQuiet, bool hasImages)
    {
        configuration.IsShellAllowed = !isQuiet && task.Environment is not null;
        configuration.IsSystemAccessAllowed = false;
        configuration.IsWebAllowed = !isQuiet;
        configuration.IsImageGenerationAllowed = !isQuiet && hasImages;

        if (task.Instructions.Length > 0)
        {
            configuration.Instructions = task.Instructions;
        }

        if (task.Engine.Model is { Length: > 0 } model && task.Engine.Provider != ProviderKind.Local)
        {
            ModelOption named = new() { Name = model };
            configuration.Model = PromptModelTarget.Named(named.Family, named.Version);
        }

        if (task.Engine.Effort is { Length: > 0 } effort)
        {
            configuration.Effort = PromptEffortTarget.Named(effort);
        }
    }
}
