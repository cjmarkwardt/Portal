namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a role or side role.
/// </summary>
public sealed record RemoveRole : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The role.</summary>
    public required string RoleId { get; init; }

    /// <summary>The role its members move to.</summary>
    public string? ReplacementRoleId { get; init; }
}
