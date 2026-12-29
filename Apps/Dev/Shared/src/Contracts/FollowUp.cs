namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change that depends on another, directly or through others.
/// </summary>
public sealed record FollowUp
{
    /// <summary>The change.</summary>
    public required ChangeLink Link { get; init; }

    /// <summary>Its product, when that is another one.</summary>
    public string? ProductName { get; init; }

    /// <summary>Its state.</summary>
    public required ChangeState State { get; init; }

    /// <summary>Whether no work is done on it until what it depends on here is merged.</summary>
    public bool Strict { get; init; }

    /// <summary>How many changes lie between, 0 for one that depends directly.</summary>
    public int Depth { get; init; }
}
