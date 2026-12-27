namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A column of a permission table.
/// </summary>
public sealed record RoleInfo
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>What sort of role it is.</summary>
    public required RoleKind Kind { get; init; }

    /// <summary>The role a side role branches off.</summary>
    public string? BaseRoleId { get; init; }

    /// <summary>The product a side role belongs to, or null.</summary>
    public string? ProductId { get; init; }

    /// <summary>Whether the viewer may give or take this role.</summary>
    public bool CanAssign { get; init; } = false;
}
