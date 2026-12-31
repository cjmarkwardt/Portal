namespace Markwardt.Portal;

/// <summary>
/// The roles accounts hold. The administrator role stays where earlier portals keep it, and their custom roles are
/// left in place, only read to give out module roles when upgrading.
/// </summary>
internal interface IRoleStore
{
    /// <summary>Lists the roles of a user.</summary>
    Task<IReadOnlyList<HeldRole>> Held(string userId, CancellationToken cancellation = default);

    /// <summary>Lists the roles of every user.</summary>
    Task<ILookup<string, HeldRole>> All(CancellationToken cancellation = default);

    /// <summary>Replaces the roles a user holds of the portal and of the given modules.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="roles">What it then holds.</param>
    /// <param name="modules">The modules whose roles are replaced; those of others stay.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Once saved.</returns>
    Task Set(string userId, IReadOnlyCollection<HeldRole> roles, IReadOnlyCollection<string> modules, CancellationToken cancellation = default);

}

/// <inheritdoc />
internal sealed class RoleStore(IDatabase database) : IRoleStore
{
    private readonly string held = """
        SELECT user_id, '' AS scope, 'admin' AS role FROM user_roles WHERE role_id = 1
        UNION ALL SELECT user_id, scope, role FROM user_grants
        """;

    /// <inheritdoc />
    public Task<IReadOnlyList<HeldRole>> Held(string userId, CancellationToken cancellation = default)
        => database.Query($"SELECT scope, role FROM ({held}) WHERE user_id = $user", row => new HeldRole(row.GetString(0), row.GetString(1)), [("$user", userId)], cancellation);

    /// <inheritdoc />
    public async Task<ILookup<string, HeldRole>> All(CancellationToken cancellation = default)
        => (await database.Query(held, row => (User: row.GetString(0), Role: new HeldRole(row.GetString(1), row.GetString(2))), cancellation: cancellation))
            .ToLookup(found => found.User, found => found.Role);

    /// <inheritdoc />
    public Task Set(string userId, IReadOnlyCollection<HeldRole> roles, IReadOnlyCollection<string> modules, CancellationToken cancellation = default)
    {
        List<(string, IReadOnlyList<(string, object?)>)> statements =
        [
            .. modules.Append(string.Empty).Distinct()
                .Select(module => ("DELETE FROM user_grants WHERE user_id = $user AND scope = $scope", (IReadOnlyList<(string, object?)>)[("$user", userId), ("$scope", module)])),
            ("DELETE FROM user_roles WHERE user_id = $user AND role_id = 1", [("$user", userId)]),
        ];
        foreach (HeldRole role in roles.Distinct())
        {
            statements.Add(role == HeldRole.Admin
                ? ("INSERT INTO user_roles(user_id, role_id) VALUES($user, 1)", [("$user", userId)])
                : ("INSERT OR IGNORE INTO user_grants(user_id, scope, role) VALUES($user, $scope, $role)", [("$user", userId), ("$scope", role.Module), ("$role", role.Id)]));
        }

        return database.Batch(statements, cancellation);
    }
}
