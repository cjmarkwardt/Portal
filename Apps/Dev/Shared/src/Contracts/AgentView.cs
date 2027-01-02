namespace Markwardt.Portal.Dev.Shared;

/// <summary>An agent as a management page shows it.</summary>
public sealed record AgentView
{
    /// <summary>The agent. What it points at is only given to those who may edit it.</summary>
    public required AgentInfo Agent { get; init; }

    /// <summary>Whose it is, or null for a suite agent.</summary>
    public Person? Owner { get; init; }

    /// <summary>Whether it is a suite agent.</summary>
    public bool IsSuite { get; init; } = false;

    /// <summary>Whether others may pick it.</summary>
    public bool IsShared { get; init; } = false;

    /// <summary>Whether others may use its owner's changes.</summary>
    public bool OthersCanUse { get; init; } = false;

    /// <summary>Whether it is paused.</summary>
    public bool IsPaused { get; init; } = false;

    /// <summary>Whether the viewer may edit it.</summary>
    public bool CanEdit { get; init; } = false;

    /// <summary>Whether the viewer sets its sharing.</summary>
    public bool CanShare { get; init; } = false;

    /// <summary>Whether the viewer may delete it, or remove it from the suite.</summary>
    public bool CanRemove { get; init; } = false;

    /// <summary>The names of the agents that help it and would be shared along with it, for its owner.</summary>
    public IReadOnlyList<string> UnsharedHelpers { get; init; } = [];

    /// <summary>Its models and usage.</summary>
    public AgentUsage Usage { get; init; } = new();
}
