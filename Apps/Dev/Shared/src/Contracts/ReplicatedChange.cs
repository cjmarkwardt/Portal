namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change linked to another by replication: a change of its own, with the same work on another line.
/// </summary>
public sealed record ReplicatedChange
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Its number.</summary>
    public required int Number { get; init; }

    /// <summary>Its title.</summary>
    public required string Title { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>Its line, if it has one.</summary>
    public string? LineName { get; init; }

    /// <summary>Whether it is the one the others were replicated from.</summary>
    public bool IsOriginal { get; init; }

    /// <summary>Its state.</summary>
    public required ChangeState State { get; init; }
}
