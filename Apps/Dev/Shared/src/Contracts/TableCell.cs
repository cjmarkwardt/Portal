namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Whether a role has a permission.
/// </summary>
public sealed record TableCell
{
    /// <summary>The column.</summary>
    public required string RoleId { get; init; }

    /// <summary>The row.</summary>
    public required string Key { get; init; }

    /// <summary>What the table says.</summary>
    public required CellState State { get; init; }

    /// <summary>Whether the role has it, all told.</summary>
    public bool IsGranted { get; init; } = false;

    /// <summary>Whether the viewer may change it.</summary>
    public bool CanEdit { get; init; } = false;
}
