namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change another depends on, as its page shows it.
/// </summary>
public sealed record ChangeDependency
{
    /// <summary>The change depended on.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether no work is done until it is merged and in the files.</summary>
    public bool Strict { get; init; }

    /// <summary>Whether it is merged and in the files.</summary>
    public bool IsMet { get; init; }

    /// <summary>The change, or null when the viewer may not see it.</summary>
    public ChangeLink? Link { get; init; }

    /// <summary>Its product, when that is another one.</summary>
    public string? ProductName { get; init; }

    /// <summary>Its state.</summary>
    public required ChangeState State { get; init; }
}
