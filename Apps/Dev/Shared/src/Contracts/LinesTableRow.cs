namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change across the lines of a maintained product.
/// </summary>
public sealed record LinesTableRow
{
    /// <summary>The change's title.</summary>
    public required string Title { get; init; }

    /// <summary>The original change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The change's address.</summary>
    public required string Address { get; init; }

    /// <summary>One per line, in the order of the table's lines.</summary>
    public IReadOnlyList<HistoryMode> Cells { get; init; } = [];
}
