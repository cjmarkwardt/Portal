namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A member of a suite.
/// </summary>
public sealed record Member
{
    /// <summary>The person.</summary>
    public required Person User { get; init; }

    /// <summary>Their email address, for those who manage members.</summary>
    public required string Email { get; init; }

    /// <summary>Their normal role.</summary>
    public required string RoleId { get; init; }

    /// <summary>Their side roles.</summary>
    public IReadOnlyList<string> SideRoleIds { get; init; } = [];

    /// <summary>Whether the viewer may change or remove them.</summary>
    public bool CanManage { get; init; } = false;
}
