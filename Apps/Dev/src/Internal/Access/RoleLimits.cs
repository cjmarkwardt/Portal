namespace Markwardt.Portal.Dev;

/// <summary>Which roles a user may give and take away, and whose.</summary>
internal interface IRoleLimits
{
    /// <summary>Whether a user may give or take a role: one below their own, or a side role that may do nothing they may not.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="roleId">The role.</param>
    /// <returns>Whether so.</returns>
    bool MayGive(SuiteState suite, string userId, string roleId);

    /// <summary>Whether a user may change or remove a member: their normal role is below the user's.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <param name="memberId">The member.</param>
    /// <returns>Whether so.</returns>
    bool MayManage(SuiteState suite, string userId, string memberId);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
internal sealed class RoleLimits(IAccess access) : IRoleLimits
{
    /// <inheritdoc />
    public bool MayGive(SuiteState suite, string userId, string roleId)
    {
        SuiteData data = suite.Data;
        if (roleId == Roles.Anyone)
        {
            return false;
        }

        if (access.IsOwner(data, userId))
        {
            return roleId == Roles.Owner || access.Ladder(data).Contains(roleId) || data.Roles.Any(role => role.Id == roleId);
        }

        if (access.Ladder(data).Contains(roleId))
        {
            return access.Rank(data, roleId) < access.Rank(data, access.RoleOf(data, userId));
        }

        return data.Roles.Any(role => role.Id == roleId)
            && access.Definitions.Select(definition => definition.Key)
                .Concat(data.Engines.Where(engine => !engine.IsLocal).Select(engine => PermissionKeys.Engine + engine.Id))
                .All(key => !access.Granted(data, null, roleId, key) || access.Has(data, userId, key))
            && suite.Products.All(product => access.Definitions.Where(definition => definition.IsProduct).Select(definition => definition.Key)
                .Concat(product.Actions.Select(action => PermissionKeys.Action + action.Id))
                .All(key => !access.Granted(data, product, roleId, key) || access.Has(data, userId, key, product)));
    }

    /// <inheritdoc />
    public bool MayManage(SuiteState suite, string userId, string memberId)
        => access.IsOwner(suite.Data, userId) || access.Rank(suite.Data, access.RoleOf(suite.Data, memberId)) < access.Rank(suite.Data, access.RoleOf(suite.Data, userId));
}
