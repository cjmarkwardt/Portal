namespace Markwardt.Portal;

/// <summary>
/// The stored invite links and who joined by them.
/// </summary>
internal interface IInviteStore
{
    /// <summary>Adds an invite.</summary>
    Task Add(Invite invite, CancellationToken cancellation = default);

    /// <summary>Lists the invites that were not taken back, the newest first.</summary>
    Task<IReadOnlyList<Invite>> List(CancellationToken cancellation = default);

    /// <summary>Finds the invite of a code.</summary>
    Task<Invite?> Find(string code, CancellationToken cancellation = default);

    /// <summary>Takes an invite back; with a module, only when it is that module's.</summary>
    Task Revoke(string id, string? appId, CancellationToken cancellation = default);

    /// <summary>Records that a user joined, using the invite up by one; false when it can no longer be used.</summary>
    /// <param name="id">The invite.</param>
    /// <param name="userId">Who joins.</param>
    /// <param name="late">Whether it may have expired since, such as for one who signed up through it while it had not.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Whether the user is in.</returns>
    Task<bool> Use(string id, string userId, bool late = false, CancellationToken cancellation = default);

    /// <summary>Notes that an account signed up through an invite, to join by it once confirmed.</summary>
    Task Pend(string userId, string? id, CancellationToken cancellation = default);

    /// <summary>Takes the invite an account was to join by once confirmed.</summary>
    Task<Invite?> Pending(string userId, CancellationToken cancellation = default);

    /// <summary>Tells whether a user joined by an invite.</summary>
    Task<bool> Has(string id, string userId, CancellationToken cancellation = default);

    /// <summary>Lists who joined by each invite and can sign in.</summary>
    Task<ILookup<string, string>> Joined(CancellationToken cancellation = default);

    /// <summary>Finds the invite a user last joined by.</summary>
    Task<Invite?> Last(string userId, CancellationToken cancellation = default);

    /// <summary>Gives back the uses of a user whose account never came to be.</summary>
    Task Release(string userId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class InviteStore(IDatabase database, TimeProvider time) : IInviteStore
{
    private readonly string columns = "SELECT i.id, i.code, i.app_id, i.uses, i.used, i.expires, i.signup, i.return_path, i.revoked, i.created FROM invites i";

    /// <inheritdoc />
    public async Task Add(Invite invite, CancellationToken cancellation = default)
        => await database.Execute(
            "INSERT INTO invites(id, code, app_id, uses, used, expires, approval, signup, return_path, revoked, created) VALUES($id, $code, $app, $uses, 0, $expires, $approval, $signup, $path, 0, $created)",
            [
                ("$id", invite.Id), ("$code", invite.Code), ("$app", invite.AppId), ("$uses", invite.Uses), ("$expires", invite.Expires?.ToUnixTimeSeconds()),
                ("$approval", false), ("$signup", invite.AllowsSignUp), ("$path", invite.ReturnPath), ("$created", Now()),
            ],
            cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<Invite>> List(CancellationToken cancellation = default)
        => database.Query($"{columns} WHERE i.revoked = 0 ORDER BY i.created DESC, i.rowid DESC", Read, cancellation: cancellation);

    /// <inheritdoc />
    public async Task<Invite?> Find(string code, CancellationToken cancellation = default)
        => (await database.Query($"{columns} WHERE i.code = $code", Read, [("$code", code)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task Revoke(string id, string? appId, CancellationToken cancellation = default)
        => await database.Execute("UPDATE invites SET revoked = 1 WHERE id = $id AND ($app IS NULL OR app_id = $app)", [("$id", id), ("$app", appId)], cancellation);

    /// <inheritdoc />
    public async Task<bool> Use(string id, string userId, bool late = false, CancellationToken cancellation = default)
    {
        if (await Has(id, userId, cancellation))
        {
            return true;
        }

        // One statement, so that two who come at once cannot both take the last use.
        int taken = await database.Execute(
            "UPDATE invites SET used = used + 1 WHERE id = $id AND revoked = 0 AND (uses IS NULL OR used < uses) AND ($late = 1 OR expires IS NULL OR expires > $now)",
            [("$id", id), ("$now", Now()), ("$late", late)],
            cancellation);
        if (taken == 0)
        {
            return false;
        }

        await database.Execute("INSERT OR IGNORE INTO invite_members(invite_id, user_id, joined) VALUES($id, $user, $now)", [("$id", id), ("$user", userId), ("$now", Now())], cancellation);
        return true;
    }

    /// <inheritdoc />
    public async Task Pend(string userId, string? id, CancellationToken cancellation = default)
        => await database.Execute(
            id is null ? "DELETE FROM invite_signups WHERE user_id = $user" : "INSERT OR REPLACE INTO invite_signups(user_id, invite_id) VALUES($user, $id)",
            [("$user", userId), ("$id", id)],
            cancellation);

    /// <inheritdoc />
    public async Task<Invite?> Pending(string userId, CancellationToken cancellation = default)
    {
        Invite? invite = (await database.Query($"{columns} JOIN invite_signups s ON s.invite_id = i.id WHERE s.user_id = $user", Read, [("$user", userId)], cancellation)).FirstOrDefault();
        await Pend(userId, null, cancellation);
        return invite;
    }

    /// <inheritdoc />
    public async Task<bool> Has(string id, string userId, CancellationToken cancellation = default)
        => await database.Scalar<long>("SELECT COUNT(*) FROM invite_members WHERE invite_id = $id AND user_id = $user", [("$id", id), ("$user", userId)], cancellation) > 0;

    /// <inheritdoc />
    public async Task<ILookup<string, string>> Joined(CancellationToken cancellation = default)
        => (await database.Query(
            "SELECT m.invite_id, m.user_id FROM invite_members m JOIN users u ON u.id = m.user_id WHERE u.disabled = 0 AND u.signup = 0 AND u.password IS NOT NULL ORDER BY m.joined, m.rowid",
            row => (Invite: row.GetString(0), User: row.GetString(1)),
            cancellation: cancellation)).ToLookup(member => member.Invite, member => member.User);

    /// <inheritdoc />
    public async Task<Invite?> Last(string userId, CancellationToken cancellation = default)
        => (await database.Query($"{columns} JOIN invite_members m ON m.invite_id = i.id WHERE m.user_id = $user ORDER BY m.joined DESC, m.rowid DESC LIMIT 1", Read, [("$user", userId)], cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task Release(string userId, CancellationToken cancellation = default)
        => await database.Batch(
            [
                ("UPDATE invites SET used = MAX(0, used - 1) WHERE id IN (SELECT invite_id FROM invite_members WHERE user_id = $user)", [("$user", userId)]),
                ("DELETE FROM invite_members WHERE user_id = $user", [("$user", userId)]),
            ],
            cancellation);

    private long Now()
        => time.GetUtcNow().ToUnixTimeSeconds();

    private Invite Read(SqliteDataReader row)
        => new()
        {
            Id = row.GetString(0),
            Code = row.GetString(1),
            AppId = row.IsDBNull(2) ? null : row.GetString(2),
            Uses = row.IsDBNull(3) ? null : row.GetInt32(3),
            Used = row.GetInt32(4),
            Expires = row.IsDBNull(5) ? null : DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(5)),
            AllowsSignUp = row.GetBoolean(6),
            ReturnPath = row.GetString(7),
            IsRevoked = row.GetBoolean(8),
            Created = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(9)),
        };
}
