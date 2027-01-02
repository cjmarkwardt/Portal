namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A product in a list.
/// </summary>
public sealed record ProductSummary
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>The kind.</summary>
    public required ProductKind Kind { get; init; }

    /// <summary>Whether in use.</summary>
    public required LifeState State { get; init; }

    /// <summary>The newest release's version.</summary>
    public string? LatestVersion { get; init; }

    /// <summary>Changes not merged or cancelled.</summary>
    public int OpenChanges { get; init; } = 0;

    /// <summary>Its lines.</summary>
    public IReadOnlyList<LineSummary> Lines { get; init; } = [];

    /// <summary>Whether the viewer may report on it.</summary>
    public bool CanReport { get; init; } = false;

    /// <summary>Whether the viewer may add changes to it that are open for work.</summary>
    public bool CanAdd { get; init; } = false;

    /// <summary>Whether the viewer may run AI work on it.</summary>
    public bool CanRunAi { get; init; } = false;
}
