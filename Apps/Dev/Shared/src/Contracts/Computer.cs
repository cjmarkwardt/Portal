namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A computer with the runner.
/// </summary>
public sealed record Computer
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>linux or windows.</summary>
    public required string Platform { get; init; }

    /// <summary>When the runner last asked for work.</summary>
    public DateTimeOffset? LastSeen { get; init; }

    /// <summary>Whether it is there now.</summary>
    public bool IsOnline { get; init; } = false;

    /// <summary>Whether it can run local engines.</summary>
    public bool IsIsolationReady { get; init; } = false;

    /// <summary>What it lacks.</summary>
    public string? IsolationProblem { get; init; }
}
