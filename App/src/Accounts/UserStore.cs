namespace Markwardt.Portal;

/// <summary>
/// The stored accounts.
/// </summary>
internal interface IUserStore
{
    /// <summary>Finds a user by identifier.</summary>
    Task<User?> Find(string id, CancellationToken cancellation = default);

    /// <summary>Finds a user by email address, ignoring case.</summary>
    Task<User?> FindByEmail(string email, CancellationToken cancellation = default);

    /// <summary>Lists every user by email.</summary>
    Task<IReadOnlyList<User>> List(CancellationToken cancellation = default);

    /// <summary>Adds a user.</summary>
    Task Add(User user, CancellationToken cancellation = default);

    /// <summary>Saves everything of a user.</summary>
    Task Save(User user, CancellationToken cancellation = default);

    /// <summary>Deletes a user with their sessions.</summary>
    Task Delete(string id, CancellationToken cancellation = default);

    /// <summary>Lists the roles of a user.</summary>
    Task<IReadOnlyList<Role>> Roles(string userId, CancellationToken cancellation = default);

    /// <summary>Replaces the roles of a user.</summary>
    Task SetRoles(string userId, IReadOnlyCollection<long> roleIds, CancellationToken cancellation = default);

    /// <summary>Counts the administrators who can sign in, leaving one user out.</summary>
    Task<long> CountOtherAdmins(string userId, CancellationToken cancellation = default);

    /// <summary>Counts the accounts that wait for approval.</summary>
    Task<long> CountWaiting(CancellationToken cancellation = default);

    /// <summary>Lists the accounts visitors made before a time and never confirmed.</summary>
    Task<IReadOnlyList<string>> Abandoned(DateTimeOffset before, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class UserStore(IDatabase database, TimeProvider time) : IUserStore
{
    private readonly string columns = "SELECT id, email, password, disabled, name, verified, pending, signup FROM users";

    /// <inheritdoc />
    public async Task<User?> Find(string id, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE id = $id", Read, [("$id", id)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<User?> FindByEmail(string email, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE email = $email", Read, [("$email", email)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public Task<IReadOnlyList<User>> List(CancellationToken cancellation = default)
        => database.Query($"{columns} ORDER BY email", Read, cancellation: cancellation);

    /// <inheritdoc />
    public async Task Add(User user, CancellationToken cancellation = default)
        => await database.Execute(
            "INSERT INTO users(id, email, password, disabled, name, verified, pending, signup, created) VALUES($id, $email, $password, $disabled, $name, $verified, $pending, $signup, $created)",
            [.. Values(user), ("$created", time.GetUtcNow().ToUnixTimeSeconds())],
            cancellation);

    /// <inheritdoc />
    public async Task Save(User user, CancellationToken cancellation = default)
        => await database.Execute(
            "UPDATE users SET email = $email, password = $password, disabled = $disabled, name = $name, verified = $verified, pending = $pending, signup = $signup WHERE id = $id",
            Values(user),
            cancellation);

    /// <inheritdoc />
    public async Task Delete(string id, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM users WHERE id = $id", [("$id", id)], cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<Role>> Roles(string userId, CancellationToken cancellation = default)
        => database.Query(
            "SELECT r.id, r.name FROM roles r JOIN user_roles u ON u.role_id = r.id WHERE u.user_id = $user ORDER BY r.name",
            row => new Role { Id = row.GetInt64(0), Name = row.GetString(1) },
            [("$user", userId)],
            cancellation);

    /// <inheritdoc />
    public Task SetRoles(string userId, IReadOnlyCollection<long> roleIds, CancellationToken cancellation = default)
        => database.Batch(
            [
                ("DELETE FROM user_roles WHERE user_id = $user", [("$user", userId)]),
                .. roleIds.Distinct().Select(role => ("INSERT INTO user_roles(user_id, role_id) SELECT $user, id FROM roles WHERE id = $role", (IReadOnlyList<(string, object?)>)[("$user", userId), ("$role", role)])),
            ],
            cancellation);

    /// <inheritdoc />
    public async Task<long> CountOtherAdmins(string userId, CancellationToken cancellation = default)
        => await database.Scalar<long>(
            "SELECT COUNT(*) FROM users u JOIN user_roles r ON r.user_id = u.id AND r.role_id = $admin WHERE u.id <> $user AND u.disabled = 0 AND u.password IS NOT NULL",
            [("$admin", Role.AdminId), ("$user", userId)],
            cancellation);

    /// <inheritdoc />
    public async Task<long> CountWaiting(CancellationToken cancellation = default)
        => await database.Scalar<long>("SELECT COUNT(*) FROM users WHERE pending = 1 AND password IS NOT NULL", cancellation: cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> Abandoned(DateTimeOffset before, CancellationToken cancellation = default)
        => database.Query("SELECT id FROM users WHERE signup = 1 AND password IS NULL AND created < $before", row => row.GetString(0), [("$before", before.ToUnixTimeSeconds())], cancellation);

    private (string, object?)[] Values(User user)
        => [
            ("$id", user.Id), ("$email", user.Email), ("$password", user.PasswordHash), ("$disabled", user.IsDisabled),
            ("$name", user.Name), ("$verified", user.IsVerified), ("$pending", user.IsPending), ("$signup", user.IsUnconfirmed),
        ];

    private User Read(SqliteDataReader row)
        => new()
        {
            Id = row.GetString(0),
            Email = row.GetString(1),
            PasswordHash = row.IsDBNull(2) ? null : row.GetString(2),
            IsDisabled = row.GetBoolean(3),
            Name = row.GetString(4),
            IsVerified = row.GetBoolean(5),
            IsPending = row.GetBoolean(6),
            IsUnconfirmed = row.GetBoolean(7),
        };
}
