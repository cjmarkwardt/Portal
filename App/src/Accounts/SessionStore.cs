namespace Markwardt.Portal;

/// <summary>
/// The signed-in browsers. A session lasts until it is ended, such as by signing out.
/// </summary>
internal interface ISessionStore
{
    /// <summary>Gets how long a browser is to keep a session cookie, which is the longest browsers allow. No session ends by age on the server.</summary>
    TimeSpan CookieLifetime { get; }

    /// <summary>Starts a portal session and returns the cookie value.</summary>
    Task<string> Create(string userId, CancellationToken cancellation = default);

    /// <summary>Starts an app session under a portal session and returns the cookie value.</summary>
    Task<string> CreateForApp(string userId, string parent, string appId, CancellationToken cancellation = default);

    /// <summary>Finds the session of a cookie value, unless its user may no longer sign in.</summary>
    Task<Session?> Find(string secret, CancellationToken cancellation = default);

    /// <summary>Tells whether a sign-in to the portal, by its stored identifier, still stands.</summary>
    Task<bool> IsSignedIn(string id, CancellationToken cancellation = default);

    /// <summary>Tells whether a portal cookie is due to be given to the browser again, so that it does not run out, and records that it is.</summary>
    Task<bool> Renew(Session session, CancellationToken cancellation = default);

    /// <summary>Tells whether an app session is old enough to be made anew through the portal, which renews the portal's cookie too.</summary>
    bool IsAging(Session session);

    /// <summary>Ends a session and the app sessions under it.</summary>
    Task Delete(string id, CancellationToken cancellation = default);

    /// <summary>Ends every session of a user, except one portal session and its app sessions.</summary>
    Task DeleteAll(string userId, string? except = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class SessionStore(IDatabase database, TimeProvider time) : ISessionStore
{
    private readonly TimeSpan renewal = TimeSpan.FromDays(1);

    private readonly TimeSpan appRenewal = TimeSpan.FromDays(30);

    /// <inheritdoc />
    public TimeSpan CookieLifetime { get; } = TimeSpan.FromDays(400);

    /// <inheritdoc />
    public async Task<string> Create(string userId, CancellationToken cancellation = default)
    {
        // Only sessions whose cookie no browser still has are cleared away.
        await database.Execute("DELETE FROM sessions WHERE renewed <= $before", [("$before", Now() - (long)CookieLifetime.TotalSeconds)], cancellation);
        return await Add(userId, null, null, cancellation);
    }

    /// <inheritdoc />
    public Task<string> CreateForApp(string userId, string parent, string appId, CancellationToken cancellation = default)
        => Add(userId, parent, appId, cancellation);

    /// <inheritdoc />
    public async Task<Session?> Find(string secret, CancellationToken cancellation = default)
        => (await database.Query(
            """
            SELECT s.id, s.user_id, s.parent, s.app_id, s.renewed
            FROM sessions s JOIN users u ON u.id = s.user_id
            WHERE s.id = $id AND u.disabled = 0 AND u.signup = 0
            """,
            row => new Session
            {
                Id = row.GetString(0),
                UserId = row.GetString(1),
                Parent = row.IsDBNull(2) ? null : row.GetString(2),
                AppId = row.IsDBNull(3) ? null : row.GetString(3),
                Renewed = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(4)),
            },
            [("$id", Secrets.Hash(secret))],
            cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<bool> IsSignedIn(string id, CancellationToken cancellation = default)
        => await database.Scalar<long>(
            "SELECT COUNT(*) FROM sessions s JOIN users u ON u.id = s.user_id WHERE s.id = $id AND s.parent IS NULL AND u.disabled = 0",
            [("$id", id)],
            cancellation) > 0;

    /// <inheritdoc />
    public async Task<bool> Renew(Session session, CancellationToken cancellation = default)
    {
        if (time.GetUtcNow() - session.Renewed < renewal)
        {
            return false;
        }

        await database.Execute("UPDATE sessions SET renewed = $now WHERE id = $id", [("$id", session.Id), ("$now", Now())], cancellation);
        return true;
    }

    /// <inheritdoc />
    public bool IsAging(Session session)
        => time.GetUtcNow() - session.Renewed >= appRenewal;

    /// <inheritdoc />
    public async Task Delete(string id, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM sessions WHERE id = $id", [("$id", id)], cancellation);

    /// <inheritdoc />
    public async Task DeleteAll(string userId, string? except = null, CancellationToken cancellation = default)
        => await database.Execute(
            "DELETE FROM sessions WHERE user_id = $user AND ($except IS NULL OR (id <> $except AND IFNULL(parent, '') <> $except))",
            [("$user", userId), ("$except", except)],
            cancellation);

    private long Now()
        => time.GetUtcNow().ToUnixTimeSeconds();

    private async Task<string> Add(string userId, string? parent, string? appId, CancellationToken cancellation)
    {
        string secret = Secrets.New();
        await database.Execute(
            "INSERT INTO sessions(id, user_id, parent, app_id, renewed) VALUES($id, $user, $parent, $app, $renewed)",
            [("$id", Secrets.Hash(secret)), ("$user", userId), ("$parent", parent), ("$app", appId), ("$renewed", Now())],
            cancellation);
        return secret;
    }
}
