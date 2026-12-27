namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sets a member's roles.
/// </summary>
public sealed record SetMemberRoles : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The user.</summary>
    public required string UserId { get; init; }

    /// <summary>The normal role.</summary>
    public required string RoleId { get; init; }

    /// <summary>The side roles.</summary>
    public IReadOnlyList<string> SideRoleIds { get; init; } = [];

    /// <summary>When given, only that product's side roles are set.</summary>
    public string? ProductId { get; init; }
}
