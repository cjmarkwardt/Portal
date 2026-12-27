namespace Markwardt.Portal.Dev;

/// <summary>An added role or a side role.</summary>
internal sealed record RoleData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>Whether a side role.</summary>
    public bool IsSide { get; set; }

    /// <summary>The role a side role branches off.</summary>
    public string? BaseRoleId { get; set; }

    /// <summary>The product a side role belongs to.</summary>
    public string? ProductId { get; set; }
}
