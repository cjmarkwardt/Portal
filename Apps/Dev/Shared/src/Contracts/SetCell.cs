namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Changes a cell.
/// </summary>
public sealed record SetCell : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product, or null.</summary>
    public string? ProductId { get; init; }

    /// <summary>The column.</summary>
    public required string RoleId { get; init; }

    /// <summary>The row.</summary>
    public required string Key { get; init; }

    /// <summary>The new value.</summary>
    public required CellState State { get; init; }
}
