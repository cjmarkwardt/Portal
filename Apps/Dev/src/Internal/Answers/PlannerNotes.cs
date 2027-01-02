namespace Markwardt.Portal.Dev;

/// <summary>The notes written for a mission's planner.</summary>
internal sealed record PlannerNotes
{
    /// <summary>The brief.</summary>
    [Description("The brief, or null when none is asked for.")]
    public string? Brief { get; init; }

    /// <summary>The summary of older picks.</summary>
    [Description("The summary of the older changes, or null when none is asked for.")]
    public string? Picks { get; init; }
}
