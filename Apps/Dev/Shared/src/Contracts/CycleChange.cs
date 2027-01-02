namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change a mission picked.
/// </summary>
public sealed record CycleChange
{
    /// <summary>Its number in the product.</summary>
    public required int Number { get; init; }

    /// <summary>Its title, which is the last it had for one that was deleted.</summary>
    public required string Title { get; init; }

    /// <summary>When it was picked.</summary>
    public required DateTimeOffset Picked { get; init; }

    /// <summary>Where the mission counts it.</summary>
    public required CycleChangeStatus Status { get; init; }

    /// <summary>The change, or null once it was deleted.</summary>
    public ChangeSummary? Change { get; init; }

    /// <summary>What goes on with it or holds it, or why it was cancelled.</summary>
    public string? Detail { get; init; }
}
