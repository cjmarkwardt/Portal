namespace Markwardt.Portal.Dev;

/// <summary>
/// Which roles someone may give, and whose they may change.
/// </summary>
internal interface IRoleLimits
{
    /// <summary>Returns whether someone may give a role.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who gives it.</param>
    /// <param name="role">The role.</param>
    /// <param name="product">The product it is given on, or null for the suite.</param>
    /// <returns>Whether they may.</returns>
    bool MayGive(SuiteData suite, string userId, Role role, ProductData? product = null);

    /// <summary>Returns whether someone may change a member's role.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who changes it.</param>
    /// <param name="memberId">The member.</param>
    /// <param name="product">The product whose role is changed, or null for the suite's, which also covers removing them.</param>
    /// <returns>Whether they may.</returns>
    bool MayManage(SuiteData suite, string userId, string memberId, ProductData? product = null);

    /// <summary>Returns whether someone may ban an account, which takes a Manager of the suite above it.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who bans.</param>
    /// <param name="targetId">The account, a member or not.</param>
    /// <returns>Whether they may.</returns>
    bool MayBan(SuiteData suite, string userId, string targetId);
}

/// <inheritdoc />
internal sealed class RoleLimits(IAccess access) : IRoleLimits
{
    /// <inheritdoc />
    public bool MayGive(SuiteData suite, string userId, Role role, ProductData? product = null)
    {
        Role own = access.RoleOf(suite, userId, product);
        return access.IsOwner(suite, userId) || (own >= Role.Manager && role < own);
    }

    /// <inheritdoc />
    public bool MayManage(SuiteData suite, string userId, string memberId, ProductData? product = null)
    {
        if (access.IsOwner(suite, userId))
        {
            return true;
        }

        Role own = access.RoleOf(suite, userId, product);
        if (own < Role.Manager || !suite.Members.TryGetValue(memberId, out MemberData? member) || member.Role >= own)
        {
            return false;
        }

        return product is null ? member.ProductRoles.Values.All(role => role < own) : access.RoleOf(suite, memberId, product) < own;
    }

    /// <inheritdoc />
    public bool MayBan(SuiteData suite, string userId, string targetId)
    {
        Role own = access.RoleOf(suite, userId);
        return userId != targetId && own >= Role.Manager && !suite.Banned.Contains(targetId)
            && (!suite.Members.TryGetValue(targetId, out MemberData? member) || member.ProductRoles.Values.Append(member.Role).Max() < own);
    }
}
