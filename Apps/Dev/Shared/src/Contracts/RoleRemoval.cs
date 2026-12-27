namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What removing a role would take with it.
/// </summary>
public sealed record RoleRemoval
{
    /// <summary>How many members have it as their normal role, who all move to another.</summary>
    public required int Members { get; init; }

    /// <summary>How many usable invite links name it, which all move to another.</summary>
    public required int InviteLinks { get; init; }

    /// <summary>How many usable invite links naming it are revoked, as they make new accounts and the viewer may not invite those.</summary>
    public required int RevokedLinks { get; init; }

    /// <summary>The side roles that branch off it, which are deleted.</summary>
    public required IReadOnlyList<RemovedSideRole> SideRoles { get; init; }
}
