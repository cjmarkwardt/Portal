namespace Markwardt.Portal.Dev;

/// <summary>What a mission's planner picks.</summary>
internal sealed record PlannerPicks
{
    /// <summary>The changes.</summary>
    [Description("The changes, none when nothing is worth doing.")]
    public required IReadOnlyList<PlannedChange> Changes { get; init; }
}
