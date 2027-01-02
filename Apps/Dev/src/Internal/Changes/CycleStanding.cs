namespace Markwardt.Portal.Dev;

/// <summary>Where a cycle stands.</summary>
internal sealed record CycleStanding
{
    /// <summary>Its state.</summary>
    public required CycleState State { get; init; }

    /// <summary>Why it waits, is paused or stopped, with people as marks.</summary>
    public string? Why { get; init; }

    /// <summary>How many of its changes are where.</summary>
    public required CycleCounts Counts { get; init; }

    /// <summary>How many changes it may pick just now, its interval aside.</summary>
    public int Room { get; init; }

    /// <summary>When it next picks, or null while it has no room to or is not active.</summary>
    public DateTimeOffset? NextPick { get; init; }
}
