namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// How the worker was started.
/// </summary>
internal sealed record WorkerOptions
{
    /// <summary>The path of the Unix socket to listen on.</summary>
    public required string Socket { get; init; }

    /// <summary>The folder the worker keeps its data in.</summary>
    public required string Data { get; init; }

    /// <summary>Whether work runs on this computer without isolation.</summary>
    public bool IsDirect { get; init; } = false;

    /// <summary>Whether it is a runner's worker rather than the server's.</summary>
    public bool IsRunner { get; init; } = false;

    /// <summary>Whether every engine is the scripted stand-in.</summary>
    public bool IsStandIn { get; init; } = false;

    /// <summary>How long restoring and building a script may take.</summary>
    public TimeSpan BuildLimit { get; init; } = TimeSpan.FromMinutes(10);
}
