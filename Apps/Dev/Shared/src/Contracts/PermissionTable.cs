namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's or product's permission table.
/// </summary>
public sealed record PermissionTable
{
    /// <summary>Roles and side roles.</summary>
    public IReadOnlyList<RoleInfo> Columns { get; init; } = [];

    /// <summary>Permissions.</summary>
    public IReadOnlyList<TableRow> Rows { get; init; } = [];

    /// <summary>The cells.</summary>
    public IReadOnlyList<TableCell> Cells { get; init; } = [];

    /// <summary>Whether the viewer may add, order and remove roles.</summary>
    public bool CanEditRoles { get; init; } = false;

    /// <summary>Whether the viewer may add and remove side roles here.</summary>
    public bool CanEditSideRoles { get; init; } = false;
}
