namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change cycle.
/// </summary>
public sealed record CycleInfo
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The prompt.</summary>
    public required string Text { get; init; }

    /// <summary>Minutes between changes.</summary>
    public int IntervalMinutes { get; init; } = 1440;

    /// <summary>How many changes at most.</summary>
    public int? MaxRuns { get; init; }

    /// <summary>Changes made.</summary>
    public int Runs { get; init; } = 0;

    /// <summary>Whether its changes complete by themselves.</summary>
    public bool AutoComplete { get; init; } = false;

    /// <summary>Whether its changes merge by themselves.</summary>
    public bool AutoMerge { get; init; } = false;

    /// <summary>Whether it is paused.</summary>
    public bool IsPaused { get; init; } = false;

    /// <summary>Why it stopped.</summary>
    public string? Problem { get; init; }

    /// <summary>Agents and levels in groups that take turns and fall back. Empty for the default.</summary>
    public IReadOnlyList<IReadOnlyList<AgentPick>> Picks { get; init; } = [];
}
