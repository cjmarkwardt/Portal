namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change that is the same work on another line.
/// </summary>
public sealed record ReplicatedChange
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Its number.</summary>
    public required int Number { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>Its line.</summary>
    public required string LineName { get; init; }

    /// <summary>Its state.</summary>
    public required ChangeState State { get; init; }
}
