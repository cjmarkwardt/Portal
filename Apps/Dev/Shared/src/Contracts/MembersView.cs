namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's members, as they are in the suite or on one product.
/// </summary>
public sealed record MembersView
{
    /// <summary>The members.</summary>
    public IReadOnlyList<Member> Members { get; init; } = [];

    /// <summary>The roles the viewer may add and invite people with.</summary>
    public IReadOnlyList<Role> Roles { get; init; } = [];

    /// <summary>Invite links, for those who manage members.</summary>
    public IReadOnlyList<SuiteInvite> Invites { get; init; } = [];

    /// <summary>Portal users who are not members.</summary>
    public IReadOnlyList<Person> Addable { get; init; } = [];

    /// <summary>The banned accounts, for managers.</summary>
    public IReadOnlyList<Person> Banned { get; init; } = [];

    /// <summary>Who tracks the suite, for managers.</summary>
    public IReadOnlyList<Person> Trackers { get; init; } = [];

    /// <summary>The banned addresses, for managers.</summary>
    public IReadOnlyList<BannedAddress> BannedAddresses { get; init; } = [];

    /// <summary>Whether the viewer may add and invite members.</summary>
    public bool CanManage { get; init; } = false;
}
