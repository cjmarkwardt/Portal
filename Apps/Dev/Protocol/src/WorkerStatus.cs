namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// What the worker is doing.
/// </summary>
public sealed record WorkerStatus
{
    /// <summary>Jobs, runs and builds it holds, running or waiting.</summary>
    public IReadOnlyList<string> JobIds { get; init; } = [];

    /// <summary>Whether work is isolated.</summary>
    public bool IsIsolated { get; init; } = false;
}
