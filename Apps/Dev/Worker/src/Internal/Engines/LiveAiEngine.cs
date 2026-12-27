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
        => [.. windows.Select(window => new UsageWindow { Name = window.Name, Percent = Math.Round(window.Used * 100, 1), Resets = window.ResetsAt })];

    private readonly ConcurrentDictionary<string, IWorkEnvironment> environments = new();

    private readonly WorkerOptions options;

    private readonly IDataFiles files;

    private readonly ISettingsStore settings;

    private readonly IPrompter prompter;

    /// <summary>Makes the engine.</summary>
    /// <param name="options">How the worker was started.</param>
    /// <param name="files">Keeps which session belongs to which change.</param>
    /// <param name="settings">Says how images are made.</param>
    public LiveAiEngine(WorkerOptions options, IDataFiles files, ISettingsStore settings)
    {
        this.options = options;
        this.files = files;
        this.settings = settings;
        prompter = new Prompter(Path.Combine(options.Data, "liveai"));
        settings.Changed += Configure;
        Configure();
    }

    /// <inheritdoc />
    public async Task<IEngineSession> Open(EngineTask task, IEngineSink sink, CancellationToken cancellation = default)
    {
        bool isQuiet = task.Kind is EngineTaskKind.Title or EngineTaskKind.Highlights or EngineTaskKind.Summary;
        string key = $"sessions/{task.ChangeId.AsId()}/{task.Engine.EngineId.AsId()}.json";
        StoredSession? stored = task.Kind is EngineTaskKind.Title or EngineTaskKind.Highlights ? null : files.Read<StoredSession>(key);
        string workspace = task.Environment?.Folder ?? stored?.Workspace ?? Path.Combine(options.Data, "scratch", task.ChangeId);
        Directory.CreateDirectory(workspace);
        string setup = Checksum($"{task.Engine.Provider}\n{task.Engine.ApiKey}\n{task.Engine.Server}");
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
        bool isTemporary = task.Kind is EngineTaskKind.Title or EngineTaskKind.Highlights || (task.Kind == EngineTaskKind.Summary && isNew);

        if (isNew && !isTemporary)
        {
            if (stored is not null && stored.Id != session.Id)
            {
                await prompter.Delete(stored.Id, cancellation);
            }

            await files.Write(key, new StoredSession { Id = session.Id, Setup = setup, Workspace = workspace }, cancellation);
        }

        // Once work goes on in this conversation, one an earlier engine of the change held is behind it: moving back starts anew.
        if (task.Kind == EngineTaskKind.Work)
        {
            await Delete($"sessions/{task.ChangeId}", file => file != key, cancellation);
        }

        Apply(session.Configuration, task, isQuiet);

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
    public async Task<ModelList> Models(ProviderKind provider, string? apiKey, string? server, CancellationToken cancellation = default)
    {
        if (provider == ProviderKind.Local)
        {
            return new ModelList { Models = [.. (await LocalSetup.ListModels(server is null ? null : new Uri(server), cancellation)).Select(name => new ModelOption { Name = name })] };
        }

        IReadOnlyList<PromptModelChoice> choices = await prompter.ListModels(Setup(new EngineSpec { EngineId = "list", Provider = provider, ApiKey = apiKey }, null), cancellation);
        List<ModelOption> models = [];

        foreach (PromptModelChoice choice in choices)
        {
            models.Add(new ModelOption { Name = choice.Id, Efforts = choice.Latest.Efforts });
            models.AddRange(choice.Versions.Where(version => version.Number is not null && version.ModelId != choice.Latest.ModelId).Select(version => new ModelOption { Name = $"{choice.Id} {version.Number}", Efforts = version.Efforts }));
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

        PromptTestResult result = await prompter.Test(Setup(engine, engine.Model), cancellation);
        return new EngineUsage { Windows = Windows(result.Windows ?? []) };
    }

    /// <inheritdoc />
    public async Task Forget(string changeId, CancellationToken cancellation = default)
    {
        await Delete($"sessions/{changeId.AsId()}", _ => true, cancellation);
        files.DeleteFolder($"sessions/{changeId}");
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
        settings.Changed -= Configure;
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
                    await prompter.Delete(stored.Id, cancellation);
                }
                catch (Exception exception) when (exception is PromptSessionException or IOException or ArgumentException)
                {
                }

                files.Delete(file);
            }
        }
    }

    private void Configure()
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
            ClaudeCommand = Command("claude"),
            CodexCommand = Command("codex"),
            LocalCommand = Command("opencode"),
            ImageGeneration = images,
            ToolProcesses = this
        };
    }

    // A service does not get the PATH of its user's shell, which is where the tools usually are.
    private string Command(string name)
        => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':')
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "bin"))
            .Select(folder => Path.Combine(folder, name))
            .FirstOrDefault(File.Exists) ?? name;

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

    private void Apply(IPromptSessionConfiguration configuration, EngineTask task, bool isQuiet)
    {
        configuration.IsShellAllowed = !isQuiet && task.Environment is not null;
        configuration.IsSystemAccessAllowed = false;
        configuration.IsWebAllowed = !isQuiet;
        configuration.IsImageGenerationAllowed = !isQuiet && prompter.Environment.ImageGeneration is not null;

        if (task.Instructions.Length > 0)
        {
            configuration.Instructions = task.Instructions;
        }

        if (task.Engine.Model is { Length: > 0 } model && task.Engine.Provider != ProviderKind.Local)
        {
            // A model with a version is written as both, such as "opus 4.5".
            int space = model.LastIndexOf(' ');
            configuration.Model = space > 0 && char.IsAsciiDigit(model[space + 1]) ? PromptModelTarget.Named(model[..space], model[(space + 1)..]) : PromptModelTarget.Named(model);
        }

        if (task.Engine.Effort is { Length: > 0 } effort)
        {
            configuration.Effort = PromptEffortTarget.Named(effort);
        }
    }
}
