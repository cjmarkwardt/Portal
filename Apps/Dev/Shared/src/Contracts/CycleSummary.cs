namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A mission as its bar shows it.
/// </summary>
public sealed record CycleSummary
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The product's name.</summary>
    public required string ProductName { get; init; }

    /// <summary>The product's address.</summary>
    public required string ProductAddress { get; init; }

    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The line's name, which for a rolling product is the product's.</summary>
    public required string LineName { get; init; }

    /// <summary>The line's address.</summary>
    public required string LineAddress { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Its state.</summary>
    public required CycleState State { get; init; }

    /// <summary>Why it waits, is paused or stopped.</summary>
    public string? Why { get; init; }

    /// <summary>How many of its changes are where.</summary>
    public required CycleCounts Counts { get; init; }

    /// <summary>How many changes it made.</summary>
    public int Runs { get; init; } = 0;

    /// <summary>How many it makes in all.</summary>
    public int? MaxRuns { get; init; }

    /// <summary>Whether it is picking now.</summary>
    public bool IsPicking { get; init; } = false;

    /// <summary>When it next picks, or null while it has no room to or is not active.</summary>
    public DateTimeOffset? NextPick { get; init; }

    /// <summary>Gets a value indicating whether it still has something to say: it is not finished, or has changes to merge.</summary>
    public bool IsCurrent => State != CycleState.Finished || Counts.Unmerged > 0;

    /// <summary>Whether the viewer may pause, resume, edit and remove it, and talk to its planner.</summary>
    public bool CanEdit { get; init; } = false;
}
