namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Where a change is.
/// </summary>
public enum ChangeState
{
    /// <summary>Not yet worked on.</summary>
    Open,

    /// <summary>The AI works on it, or is queued to.</summary>
    Working,

    /// <summary>Its work is paused or failed and waits.</summary>
    Paused,

    /// <summary>Worked on and waiting for what comes next.</summary>
    Ready,

    /// <summary>Marked complete.</summary>
    Complete,

    /// <summary>Waiting in the merge queue or being merged.</summary>
    Merging,

    /// <summary>Merged into its line.</summary>
    Merged,

    /// <summary>Part of a release.</summary>
    Released,

    /// <summary>Its merge failed.</summary>
    Failed,

    /// <summary>Cancelled.</summary>
    Cancelled,

    /// <summary>Reported, and waiting for a developer to open it before any work.</summary>
    Report
}
