namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Live AI as the worker uses it: made once an engine is first asked something, so that a computer without engines needs
/// no AI tool, and kept at the tools there are.
/// </summary>
internal interface IPrompters : IAsyncDisposable
{
    /// <summary>Gets a value indicating whether there may be conversations kept.</summary>
    bool HasSessions { get; }

    /// <summary>Gets what runs an engine's prompts.</summary>
    /// <param name="engine">The engine, or null for what runs no prompt.</param>
    /// <returns>Live AI, with the tools where they are now.</returns>
    IPrompter For(EngineSpec? engine = null);

    /// <summary>Says how Live AI reaches an engine.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>The setup, whose account is the folder of the engine's sign-in.</returns>
    PromptSetup Setup(EngineSpec engine);

    /// <summary>Gets which of Live AI's providers one of Dev's is.</summary>
    /// <param name="provider">Dev's.</param>
    /// <returns>Live AI's.</returns>
    PromptProvider Named(ProviderKind provider);

    /// <summary>Gets the folder that holds all of a sign-in.</summary>
    /// <param name="signIn">The sign-in.</param>
    /// <returns>The folder.</returns>
    string Folder(string signIn);

    /// <summary>Uses the tool an installer put there from now on, whatever else is found.</summary>
    /// <param name="provider">Whose tool.</param>
    /// <param name="path">Where it is.</param>
    /// <param name="cancellation">Cancels keeping it.</param>
    /// <returns>A task that completes once it is kept.</returns>
    Task Use(ProviderKind provider, string path, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Prompters : IPrompters
{
    private readonly string toolsFile = "tools.json";

    // Marks the sessions of questions, which are only left when the worker ended while one was answered.
    private readonly string questionLabel = LiveAiEngine.QuestionLabel;

    private readonly Lock gate = new();

    private readonly Dictionary<bool, IPrompter> prompters = [];

    private readonly WorkerOptions options;

    private readonly IDataFiles files;

    private readonly IFileProgram program;

    private readonly IWorkplaces places;

    private readonly Dictionary<ProviderKind, string> installed;

    // Replaced when one changes, so that the environment stays the same while none does.
    private IReadOnlyDictionary<Uri, string> serverCommands = new Dictionary<Uri, string>();

    /// <summary>Makes it.</summary>
    /// <param name="options">How the worker was started.</param>
    /// <param name="files">Keeps where installed tools are.</param>
    /// <param name="program">Searches and copies files where they are.</param>
    /// <param name="places">Starts what the AI's tools run.</param>
    public Prompters(WorkerOptions options, IDataFiles files, IFileProgram program, IWorkplaces places)
    {
        this.options = options;
        this.files = files;
        this.program = program;
        this.places = places;
        installed = files.Read<Dictionary<ProviderKind, string>>(toolsFile) ?? [];
    }

    /// <inheritdoc />
    public bool HasSessions
    {
        get
        {
            lock (gate)
            {
                return prompters.Count > 0 || Directory.Exists(Conversations);
            }
        }
    }

    private string Conversations => Path.Combine(options.Data, "conversations");

    /// <inheritdoc />
    public IPrompter For(EngineSpec? engine = null)
    {
        // One that runs a single prompt at a time on a model server counts them for itself, so all engines held to that share one.
        bool isOneAtATime = engine is { Provider: ProviderKind.Local, IsOnePromptAtATime: true };
        lock (gate)
        {
            if (!prompters.TryGetValue(isOneAtATime, out IPrompter? prompter))
            {
                PromptEnvironment environment = new() { LocalPrompts = isOneAtATime ? 1 : int.MaxValue, ToolProcesses = places, FileToolCommand = program.Command };
                prompter = options.Open(Conversations, environment);
                prompters[isOneAtATime] = prompter;
                _ = Clear(prompter);
            }

            PromptEnvironment found = prompter.Environment with
            {
                ClaudeCommand = Tool(prompter, ProviderKind.Claude) ?? prompter.Environment.ClaudeCommand,
                CodexCommand = Tool(prompter, ProviderKind.Codex) ?? prompter.Environment.CodexCommand,
                CopilotCommand = Tool(prompter, ProviderKind.Copilot) ?? prompter.Environment.CopilotCommand,
                LocalCommand = Tool(prompter, ProviderKind.Local) ?? prompter.Environment.LocalCommand,
                LocalServerCommands = ServerCommands(engine),
            };
            if (found != prompter.Environment)
            {
                prompter.Reconfigure(found);
            }

            return prompter;
        }
    }

    /// <inheritdoc />
    public PromptSetup Setup(EngineSpec engine)
        => engine.Provider switch
        {
            ProviderKind.Claude => new ClaudeSetup { ApiKey = engine.ApiKey, Account = Account(engine, "claude"), BaseUrl = Address(engine), Connectors = Connectors(engine) },
            ProviderKind.Codex => new CodexSetup { ApiKey = engine.ApiKey, Account = Account(engine, "codex"), BaseUrl = Address(engine), Connectors = Connectors(engine) },
            ProviderKind.Copilot => new CopilotSetup { ApiKey = engine.ApiKey, Account = Account(engine, "copilot") },
            _ => new LocalSetup
            {
                Server = Server(engine.Server),
                Model = engine.Model is { Length: > 0 } model ? model : null,
                Contexts = engine.ContextTokens is { } tokens ? PromptCapabilityContexts.All(tokens) : null,
            },
        };

    /// <inheritdoc />
    public PromptProvider Named(ProviderKind provider)
        => provider switch
        {
            ProviderKind.Claude => PromptProvider.Claude,
            ProviderKind.Codex => PromptProvider.Codex,
            ProviderKind.Copilot => PromptProvider.Copilot,
            _ => PromptProvider.Local,
        };

    /// <inheritdoc />
    public string Folder(string signIn)
        => Path.Combine(options.Data, "sign-ins", signIn.AsId());

    /// <inheritdoc />
    public async Task Use(ProviderKind provider, string path, CancellationToken cancellation = default)
    {
        Dictionary<ProviderKind, string> kept;
        lock (gate)
        {
            installed[provider] = path;
            kept = new(installed);
        }

        await files.Write(toolsFile, kept, cancellation);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        List<IPrompter> made;
        lock (gate)
        {
            made = [.. prompters.Values];
            prompters.Clear();
        }

        foreach (IPrompter prompter in made)
        {
            await prompter.DisposeAsync();
        }
    }

    // What an installer put there may not be what is found first, such as where an older one is on the PATH.
    private string? Tool(IPrompter prompter, ProviderKind provider)
        => installed.TryGetValue(provider, out string? path) && File.Exists(path) ? path : prompter.Tools.Find(Named(provider));

    // A key takes the place of a sign-in.
    private string? Account(EngineSpec engine, string tool)
        => engine is { ApiKey: null, SignIn: { } signIn } ? Path.Combine(Folder(signIn), tool) : null;

    private Uri? Address(EngineSpec engine)
        => engine.Address is { Length: > 0 } address ? new Uri(address) : null;

    // A key has no account that services could be linked to.
    private IReadOnlyList<string>? Connectors(EngineSpec engine)
        => engine is { ApiKey: null, Connectors.Count: > 0 } ? engine.Connectors : null;

    // The commands known so far, with the one of a local engine's server as it is now.
    private IReadOnlyDictionary<Uri, string> ServerCommands(EngineSpec? engine)
    {
        if (engine is not { Provider: ProviderKind.Local })
        {
            return serverCommands;
        }

        Uri server = Server(engine.Server) ?? LocalSetup.DefaultServer;
        if (serverCommands.GetValueOrDefault(server) != engine.ServerCommand)
        {
            Dictionary<Uri, string> changed = new(serverCommands);
            changed.Remove(server);
            if (engine.ServerCommand is { } command)
            {
                changed[server] = command;
            }

            serverCommands = changed;
        }

        return serverCommands;
    }

    // Servers are asked below the version of their API, which an address is often given without.
    private Uri? Server(string? address)
        => address is null ? null
            : new Uri(address) is { AbsolutePath: "/" } bare ? new Uri(bare, "v1")
            : new Uri(address);

    private async Task Clear(IPrompter prompter)
    {
        try
        {
            await prompter.Prune(TimeSpan.Zero, session => session.Labels.ContainsKey(questionLabel));
        }
        catch (PromptException)
        {
            // They are tried again with the next start.
        }
    }
}
