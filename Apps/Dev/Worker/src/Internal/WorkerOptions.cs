namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// How the worker was started.
/// </summary>
internal sealed record WorkerOptions
{
    /// <summary>Reads them from the variables whoever started the worker set.</summary>
    /// <returns>The options, or null when it was not told where to work.</returns>
    public static WorkerOptions? Read()
        => Environment.GetEnvironmentVariable(WorkerEnvironment.Socket) is { Length: > 0 } socket && Environment.GetEnvironmentVariable(WorkerEnvironment.Data) is { Length: > 0 } data
            ? new()
            {
                Socket = socket,
                Data = Path.GetFullPath(data),
                IsDirect = Environment.GetEnvironmentVariable(WorkerEnvironment.Sandbox) == "direct",
                IsRunner = Environment.GetEnvironmentVariable(WorkerEnvironment.Runner) == "1",
                IsFresh = Environment.GetEnvironmentVariable(WorkerEnvironment.Fresh) == "1",
            }
            : null;

    /// <summary>The path of the Unix socket to listen on.</summary>
    public required string Socket { get; init; }

    /// <summary>The folder the worker keeps its data in.</summary>
    public required string Data { get; init; }

    /// <summary>Whether work runs on this computer without isolation.</summary>
    public bool IsDirect { get; init; } = false;

    /// <summary>Whether it is a runner's worker rather than the server's.</summary>
    public bool IsRunner { get; init; } = false;

    /// <summary>Whether the jobs kept from before are dropped instead of taken up.</summary>
    public bool IsFresh { get; init; } = false;

    /// <summary>Makes what tests use in place of Live AI, for the folder it keeps its data in, or null for the real one.</summary>
    public Func<string, PromptEnvironment, IPrompter>? Prompter { get; init; }

    /// <summary>Where OpenAI's API is asked for images, or null for the real one; only tests set it.</summary>
    public Uri? OpenAi { get; init; }

    /// <summary>How long restoring and building a script may take.</summary>
    public TimeSpan BuildLimit { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>Opens Live AI.</summary>
    /// <param name="folder">Where it keeps its data.</param>
    /// <param name="environment">What it runs in.</param>
    /// <returns>Live AI, or what tests use in its place.</returns>
    public IPrompter Open(string folder, PromptEnvironment environment)
        => Prompter?.Invoke(folder, environment) ?? new Prompter(folder, environment: environment);
}
