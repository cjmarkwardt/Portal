namespace Markwardt.Portal;

/// <summary>
/// The stored roles and what they grant.
/// </summary>
internal interface IRoleStore
{
    /// <summary>Lists the roles, the administrator first.</summary>
    Task<IReadOnlyList<Role>> List(CancellationToken cancellation = default);

    /// <summary>Adds a role.</summary>
    Task Add(string name, CancellationToken cancellation = default);

    /// <summary>Renames a role other than the administrator.</summary>
    Task Rename(long id, string name, CancellationToken cancellation = default);

    /// <summary>Deletes a role other than the administrator.</summary>
    Task Delete(long id, CancellationToken cancellation = default);

    /// <summary>Lists what a role grants.</summary>
    Task<IReadOnlyList<Grant>> Grants(long roleId, CancellationToken cancellation = default);

    /// <summary>Replaces what a role grants.</summary>
    Task SetGrants(long roleId, IReadOnlyCollection<Grant> grants, CancellationToken cancellation = default);

    /// <summary>Lists what the roles of a user grant together.</summary>
    Task<IReadOnlyList<Grant>> UserGrants(string userId, CancellationToken cancellation = default);

    /// <summary>Lists the users who have a role.</summary>
    Task<IReadOnlyList<string>> Members(long roleId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class RoleStore(IDatabase database) : IRoleStore
{
    /// <inheritdoc />
    public Task<IReadOnlyList<Role>> List(CancellationToken cancellation = default)
        => database.Query("SELECT id, name FROM roles ORDER BY id <> $admin, name", row => new Role { Id = row.GetInt64(0), Name = row.GetString(1) }, [("$admin", Role.AdminId)], cancellation);

    /// <inheritdoc />
    public async Task Add(string name, CancellationToken cancellation = default)
        => await database.Execute("INSERT INTO roles(name) VALUES($name)", [("$name", name)], cancellation);

    /// <inheritdoc />
    public async Task Rename(long id, string name, CancellationToken cancellation = default)
        => await database.Execute("UPDATE roles SET name = $name WHERE id = $id AND id <> $admin", [("$id", id), ("$name", name), ("$admin", Role.AdminId)], cancellation);

    /// <inheritdoc />
    public async Task Delete(long id, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM roles WHERE id = $id AND id <> $admin", [("$id", id), ("$admin", Role.AdminId)], cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<Grant>> Grants(long roleId, CancellationToken cancellation = default)
        => database.Query("SELECT app_id, permission FROM role_permissions WHERE role_id = $role", Read, [("$role", roleId)], cancellation);

    /// <inheritdoc />
    public Task SetGrants(long roleId, IReadOnlyCollection<Grant> grants, CancellationToken cancellation = default)
        => database.Batch(
            [
                ("DELETE FROM role_permissions WHERE role_id = $role", [("$role", roleId)]),
                .. grants.Distinct().Select(grant => (
                    "INSERT INTO role_permissions(role_id, app_id, permission) SELECT $role, id, $permission FROM apps WHERE id = $app AND $role <> $admin",
                    (IReadOnlyList<(string, object?)>)[("$role", roleId), ("$app", grant.AppId), ("$permission", grant.Permission), ("$admin", Role.AdminId)])),
            ],
            cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<Grant>> UserGrants(string userId, CancellationToken cancellation = default)
        => database.Query("SELECT DISTINCT p.app_id, p.permission FROM role_permissions p JOIN user_roles u ON u.role_id = p.role_id WHERE u.user_id = $user", Read, [("$user", userId)], cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> Members(long roleId, CancellationToken cancellation = default)
        => database.Query("SELECT user_id FROM user_roles WHERE role_id = $role", row => row.GetString(0), [("$role", roleId)], cancellation);

    private Grant Read(SqliteDataReader row)
        => new(row.GetString(0), row.GetString(1));
}
