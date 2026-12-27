namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's members.
/// </summary>
public sealed record MembersView
{
    /// <summary>The members.</summary>
    public IReadOnlyList<Member> Members { get; init; } = [];

    /// <summary>The roles and side roles.</summary>
    public IReadOnlyList<RoleInfo> Roles { get; init; } = [];

    /// <summary>Invite links, for those who manage members.</summary>
    public IReadOnlyList<SuiteInvite> Invites { get; init; } = [];

    /// <summary>Portal users who are not members.</summary>
    public IReadOnlyList<Person> Addable { get; init; } = [];

    /// <summary>Whether the viewer may add and invite members.</summary>
    public bool CanManage { get; init; } = false;

    /// <summary>Whether the viewer may give roles.</summary>
    public bool CanAssign { get; init; } = false;
}
