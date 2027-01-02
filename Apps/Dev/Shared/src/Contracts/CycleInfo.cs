namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The settings of a mission.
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

    /// <summary>How many of its changes it keeps working.</summary>
    public int AtOnce { get; init; } = 1;

    /// <summary>Minutes between picks.</summary>
    public int IntervalMinutes { get; init; } = 1440;

    /// <summary>How many unmerged changes it has at most, or null for any number.</summary>
    public int? MaxUnmerged { get; init; }

    /// <summary>How many changes it makes in all, or null for any number.</summary>
    public int? MaxRuns { get; init; }

    /// <summary>Whether its changes complete by themselves.</summary>
    public bool AutoComplete { get; init; } = false;

    /// <summary>Whether its changes merge by themselves.</summary>
    public bool AutoMerge { get; init; } = false;

    /// <summary>About how many minutes lie between the reports of the AI on its changes, 0 for none.</summary>
    public int StatusMinutes { get; init; } = 20;

    /// <summary>Whether the AI first says what it understood of a prompt on its changes.</summary>
    public bool ConfirmsPrompts { get; init; } = false;

    /// <summary>Shared agents in groups that take turns and fall back. Empty for the default.</summary>
    public IReadOnlyList<IReadOnlyList<string>> AgentIds { get; init; } = [];
}
