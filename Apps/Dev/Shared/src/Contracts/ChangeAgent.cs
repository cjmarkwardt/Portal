namespace Markwardt.Portal.Dev.Shared;

/// <summary>The agent and level of a change, as its page shows them.</summary>
public sealed record ChangeAgent
{
    /// <summary>The agent and level.</summary>
    public required AgentPick Pick { get; init; }

    /// <summary>The agent's name.</summary>
    public required string AgentName { get; init; }

    /// <summary>The level's name.</summary>
    public required string LevelName { get; init; }

    /// <summary>The level's usage.</summary>
    public required LevelUsage Usage { get; init; }

    /// <summary>Whether it is only what would be used when work starts.</summary>
    public bool IsDefault { get; init; } = false;

    /// <summary>Whether work waits for it.</summary>
    public bool IsWaiting { get; init; } = false;

    /// <summary>Whether the agent is no longer in the suite.</summary>
    public bool IsGone { get; init; } = false;

    /// <summary>For its owner, on an unshared personal agent: whether others may use this change.</summary>
    public bool? OthersCanUse { get; init; }
}
