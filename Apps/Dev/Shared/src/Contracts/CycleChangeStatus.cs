namespace Markwardt.Portal.Dev.Shared;

/// <summary>Where a mission counts one of its changes.</summary>
public enum CycleChangeStatus
{
    /// <summary>Worked on or merging, or waiting for something to become available.</summary>
    Working,

    /// <summary>Open, ready or complete, so a person goes on with it.</summary>
    NeedsYou,

    /// <summary>Paused otherwise, or failed.</summary>
    Stuck,

    /// <summary>Merged, released or not.</summary>
    Merged,

    /// <summary>Cancelled or deleted, which is not counted.</summary>
    Gone,
}
