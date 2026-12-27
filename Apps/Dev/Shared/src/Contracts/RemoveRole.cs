namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a role or side role. The side roles that branch off a role are deleted with it.
/// </summary>
public sealed record RemoveRole : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The role.</summary>
    public required string RoleId { get; init; }

    /// <summary>The role its members move to, or signed-in for no normal role. Required when any member has the role.</summary>
    public string? ReplacementRoleId { get; init; }

    /// <summary>The role that usable invite links naming it move to, or signed-in for no normal role. Required when there are any.</summary>
    public string? InviteRoleId { get; init; }
}
