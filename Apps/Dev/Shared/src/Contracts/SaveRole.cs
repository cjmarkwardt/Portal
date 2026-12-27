namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or renames and reorders a role.
/// </summary>
public sealed record SaveRole : IRequest<IdResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The role, or null for a new one.</summary>
    public string? RoleId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Its place among the added roles, 0 the lowest.</summary>
    public required int Position { get; init; }
}
