namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A line's page.
/// </summary>
public sealed record LineView
{
    /// <summary>The line.</summary>
    public required LineSummary Line { get; init; }

    /// <summary>The product.</summary>
    public required string ProductName { get; init; }

    /// <summary>The product's kind.</summary>
    public required ProductKind Kind { get; init; }

    /// <summary>Whether the product is in use.</summary>
    public required LifeState State { get; init; }

    /// <summary>What the viewer may do on the product.</summary>
    public IReadOnlyList<string> Can { get; init; } = [];

    /// <summary>Its changes.</summary>
    public required LineChanges Changes { get; init; }

    /// <summary>Past releases, newest first.</summary>
    public IReadOnlyList<ReleaseSummary> Releases { get; init; } = [];

    /// <summary>What it uses.</summary>
    public IReadOnlyList<UsedLine> Uses { get; init; } = [];

    /// <summary>What it could use, one entry per line.</summary>
    public IReadOnlyList<UsedLine> CanUse { get; init; } = [];

    /// <summary>The lines of the lines table.</summary>
    public IReadOnlyList<LineSummary> TableLines { get; init; } = [];

    /// <summary>Which lines have each change.</summary>
    public IReadOnlyList<LinesTableRow> Table { get; init; } = [];
}
