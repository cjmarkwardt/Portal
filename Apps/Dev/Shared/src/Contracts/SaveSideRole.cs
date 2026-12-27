namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or renames a side role.
/// </summary>
public sealed record SaveSideRole : IRequest<IdResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The side role, or null for a new one.</summary>
    public string? RoleId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The role it branches off.</summary>
    public required string BaseRoleId { get; init; }

    /// <summary>The product it belongs to.</summary>
    public string? ProductId { get; init; }
}
