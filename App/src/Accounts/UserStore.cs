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

    /// <summary>Lists every user by name and email.</summary>
    Task<IReadOnlyList<User>> List(CancellationToken cancellation = default);

    /// <summary>Adds a user.</summary>
    Task Add(User user, CancellationToken cancellation = default);

    /// <summary>Saves everything of a user.</summary>
    Task Save(User user, CancellationToken cancellation = default);

    /// <summary>Deletes a user with all that hangs on it, the mail sent to it included.</summary>
    Task Delete(string id, CancellationToken cancellation = default);

    /// <summary>As <see cref="Delete(string, CancellationToken)" />, after running statements in the same transaction.</summary>
    Task Delete(string id, IReadOnlyList<(string Sql, IReadOnlyList<(string Name, object? Value)> Parameters)> before, CancellationToken cancellation = default);

    /// <summary>Counts the administrators who can sign in, leaving one user out.</summary>
    Task<long> CountOtherAdmins(string userId, CancellationToken cancellation = default);

    /// <summary>Counts the accounts whose address still has to be confirmed before they can sign in.</summary>
    Task<long> CountUnconfirmed(CancellationToken cancellation = default);

    /// <summary>Lists the accounts made before a time and never confirmed.</summary>
    Task<IReadOnlyList<string>> Abandoned(DateTimeOffset before, CancellationToken cancellation = default);

    /// <summary>Lists the accounts with a name, leaving out unconfirmed ones made before a time.</summary>
    Task<IReadOnlyList<User>> Named(string key, DateTimeOffset abandoned, CancellationToken cancellation = default);

    /// <summary>Tells whether an older account has the same name, so that this one is asked for another.</summary>
    Task<bool> IsNameShared(string id, CancellationToken cancellation = default);

    /// <summary>Brings what names are compared by up to date, which an earlier portal does not keep.</summary>
    Task IndexNames(CancellationToken cancellation = default);

    /// <summary>Lets in the accounts that an earlier portal kept waiting for approval.</summary>
    Task AdmitWaiting(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class UserStore(IDatabase database, TimeProvider time) : IUserStore
{
    private readonly string columns =
        "SELECT u.id, u.email, u.password, u.disabled, u.name, u.verified, u.signup, u.unproven, a.version FROM users u LEFT JOIN avatars a ON a.user_id = u.id";

    /// <inheritdoc />
    public async Task<User?> Find(string id, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE u.id = $id", Read, [("$id", id)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<User?> FindByEmail(string email, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE u.email = $email", Read, [("$email", email)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public Task<IReadOnlyList<User>> List(CancellationToken cancellation = default)
        => database.Query($"{columns} ORDER BY u.name_key, u.email", Read, cancellation: cancellation);

    /// <inheritdoc />
    public async Task Add(User user, CancellationToken cancellation = default)
        => await database.Execute(
            """
            INSERT INTO users(id, email, password, disabled, name, name_key, verified, signup, unproven, created)
            VALUES($id, $email, $password, $disabled, $name, $key, $verified, $signup, $unproven, $created)
            """,
            [.. Values(user), ("$created", time.GetUtcNow().ToUnixTimeSeconds())],
            cancellation);

    /// <inheritdoc />
    public async Task Save(User user, CancellationToken cancellation = default)
        => await database.Execute(
            "UPDATE users SET email = $email, password = $password, disabled = $disabled, name = $name, name_key = $key, verified = $verified, signup = $signup, unproven = $unproven WHERE id = $id",
            Values(user),
            cancellation);

    /// <inheritdoc />
    public Task Delete(string id, CancellationToken cancellation = default)
        => Delete(id, [], cancellation);

    /// <inheritdoc />
    public Task Delete(string id, IReadOnlyList<(string Sql, IReadOnlyList<(string Name, object? Value)> Parameters)> before, CancellationToken cancellation = default)
    {
        IReadOnlyList<(string, object?)> user = [("$id", id)];
        return database.Batch(
            [
                .. before,
                ("DELETE FROM mail WHERE user_id = $id OR recipient COLLATE NOCASE IN (SELECT email FROM users WHERE id = $id)", user),
                // Notices that name the account go with it, whoever's they are.
                ("DELETE FROM notices WHERE instr(' ' || names || ' ', ' ' || $id || ' ') > 0", user),
                ("DELETE FROM name_holds WHERE email IN (SELECT email FROM users WHERE id = $id)", user),
                ("DELETE FROM users WHERE id = $id", user),
            ],
            cancellation);
    }

    /// <inheritdoc />
    public async Task<long> CountOtherAdmins(string userId, CancellationToken cancellation = default)
        => await database.Scalar<long>(
            "SELECT COUNT(*) FROM users u JOIN user_roles r ON r.user_id = u.id AND r.role_id = 1 WHERE u.id <> $user AND u.disabled = 0 AND u.signup = 0 AND u.password IS NOT NULL",
            [("$user", userId)],
            cancellation);

    /// <inheritdoc />
    public async Task<long> CountUnconfirmed(CancellationToken cancellation = default)
        => await database.Scalar<long>("SELECT COUNT(*) FROM users WHERE signup = 1 AND disabled = 0", cancellation: cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> Abandoned(DateTimeOffset before, CancellationToken cancellation = default)
        => database.Query("SELECT id FROM users WHERE signup = 1 AND created < $before", row => row.GetString(0), [("$before", before.ToUnixTimeSeconds())], cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<User>> Named(string key, DateTimeOffset abandoned, CancellationToken cancellation = default)
        => database.Query(
            $"{columns} WHERE u.name_key = $key AND NOT (u.signup = 1 AND u.created < $before)",
            Read,
            [("$key", key), ("$before", abandoned.ToUnixTimeSeconds())],
            cancellation);

    /// <inheritdoc />
    public async Task<bool> IsNameShared(string id, CancellationToken cancellation = default)
        => await database.Scalar<long>(
            """
            SELECT COUNT(*) FROM users u JOIN users o ON o.name_key = u.name_key AND (o.created < u.created OR (o.created = u.created AND o.rowid < u.rowid))
            WHERE u.id = $id AND u.name_key <> ''
            """,
            [("$id", id)],
            cancellation) > 0;

    /// <inheritdoc />
    public async Task IndexNames(CancellationToken cancellation = default)
    {
        foreach ((string id, string name, string key) in await database.Query("SELECT id, name, name_key FROM users", row => (row.GetString(0), row.GetString(1), row.GetString(2)), cancellation: cancellation))
        {
            string current = PersonName.Key(name);
            if (current != key)
            {
                await database.Execute("UPDATE users SET name_key = $key WHERE id = $id", [("$id", id), ("$key", current)], cancellation);
            }
        }
    }

    /// <inheritdoc />
    public async Task AdmitWaiting(CancellationToken cancellation = default)
        => await database.Execute("UPDATE users SET disabled = CASE WHEN password IS NULL THEN disabled ELSE 0 END, pending = 0 WHERE pending = 1", cancellation: cancellation);

    private (string, object?)[] Values(User user)
        => [
            ("$id", user.Id), ("$email", user.Email), ("$password", user.PasswordHash), ("$disabled", user.IsDisabled), ("$name", user.Name),
            ("$key", PersonName.Key(user.Name)), ("$verified", user.IsVerified), ("$signup", user.IsUnconfirmed), ("$unproven", user.IsUnproven),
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
            IsUnconfirmed = row.GetBoolean(6),
            IsUnproven = row.GetBoolean(7),
            AvatarVersion = row.IsDBNull(8) ? null : row.GetString(8),
        };
}
