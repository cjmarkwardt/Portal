namespace Markwardt.Portal.Dev;

/// <summary>A change as a planner's answer gives it.</summary>
internal sealed record PlannedChange
{
    /// <summary>The title.</summary>
    [Description("What the change is, in at most ten words.")]
    public required string Title { get; init; }

    /// <summary>The prompt.</summary>
    [Description("What its agent is to do.")]
    public required string Prompt { get; init; }
}
