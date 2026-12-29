namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A runner registered to the viewer's account.
/// </summary>
public sealed record Runner
{
    /// <summary>The registration.</summary>
    public required string Id { get; init; }

    /// <summary>What the computer calls itself to the pages on it.</summary>
    public required string MachineId { get; init; }

    /// <summary>The computer's name.</summary>
    public required string Name { get; init; }

    /// <summary>linux or windows.</summary>
    public required string Platform { get; init; }

    /// <summary>When it was last there.</summary>
    public DateTimeOffset? LastSeen { get; init; }

    /// <summary>Whether it is connected.</summary>
    public bool IsOnline { get; init; } = false;

    /// <summary>Whether local engines can run on it.</summary>
    public bool IsIsolationReady { get; init; } = false;

    /// <summary>What is missing for them.</summary>
    public string? IsolationProblem { get; init; }

    /// <summary>The viewer's engines on it.</summary>
    public IReadOnlyList<LocalEngine> Engines { get; init; } = [];
}
