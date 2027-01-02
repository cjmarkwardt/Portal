namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A mission's page.
/// </summary>
public sealed record CycleView
{
    /// <summary>What its bar shows.</summary>
    public required CycleSummary Summary { get; init; }

    /// <summary>Its settings.</summary>
    public required CycleInfo Info { get; init; }

    /// <summary>What the viewer may do on the product.</summary>
    public IReadOnlyList<string> Can { get; init; } = [];

    /// <summary>Whether its line, product and suite are in use.</summary>
    public bool IsInUse { get; init; } = true;

    /// <summary>Its changes, newest first.</summary>
    public IReadOnlyList<CycleChange> Changes { get; init; } = [];

    /// <summary>Its discussion, oldest first.</summary>
    public IReadOnlyList<Comment> Comments { get; init; } = [];

    /// <summary>Whether only moderators comment.</summary>
    public bool DiscussionLocked { get; init; } = false;

    /// <summary>Its planner, for developers.</summary>
    public PlannerView? Planner { get; init; }
}
