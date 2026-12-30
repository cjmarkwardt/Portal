namespace Markwardt.Portal.Dev.Shared;

/// <summary>A runner an account has registered.</summary>
public sealed record Runner
{
    /// <summary>Its identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The computer it is on.</summary>
    public required string MachineId { get; init; }

    /// <summary>The computer's name.</summary>
    public required string Name { get; init; }

    /// <summary>Its operating system.</summary>
    public required string Platform { get; init; }

    /// <summary>When it was last heard from.</summary>
    public DateTimeOffset? LastSeen { get; init; }

    /// <summary>Whether it is connected.</summary>
    public bool IsOnline { get; init; } = false;

    /// <summary>Whether it can isolate the AI's work.</summary>
    public bool IsIsolationReady { get; init; } = false;

    /// <summary>What it lacks for that.</summary>
    public string? IsolationProblem { get; init; }

    /// <summary>The account's engines on it.</summary>
    public IReadOnlyList<RunnerEngine> Engines { get; init; } = [];

    /// <summary>The account's image engines on it.</summary>
    public IReadOnlyList<RunnerImageEngine> ImageEngines { get; init; } = [];
}
