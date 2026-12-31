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

    /// <summary>Finds the session of a cookie value, unless its user may no longer sign in.</summary>
    Task<Session?> Find(string secret, CancellationToken cancellation = default);

    /// <summary>Tells whether a sign-in to the portal, by its stored identifier, still stands.</summary>
    Task<bool> IsSignedIn(string id, CancellationToken cancellation = default);

    /// <summary>Tells whether a portal cookie is due to be given to the browser again, so that it does not run out, and records that it is.</summary>
    Task<bool> Renew(Session session, CancellationToken cancellation = default);

    /// <summary>Ends a session and the app sessions under it.</summary>
    Task Delete(string id, CancellationToken cancellation = default);

    /// <summary>Ends every session of a user, except one portal session and its app sessions.</summary>
    Task DeleteAll(string userId, string? except = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class SessionStore(IDatabase database, TimeProvider time) : ISessionStore
{
    private readonly TimeSpan renewal = TimeSpan.FromDays(1);

    /// <inheritdoc />
    public TimeSpan CookieLifetime { get; } = TimeSpan.FromDays(400);

    /// <inheritdoc />
    public async Task<string> Create(string userId, CancellationToken cancellation = default)
    {
        // Only sessions whose cookie no browser still has are cleared away.
        await database.Execute("DELETE FROM sessions WHERE renewed <= $before", [("$before", Now() - (long)CookieLifetime.TotalSeconds)], cancellation);
        return await Add(userId, cancellation);
    }

    /// <inheritdoc />
    public async Task<Session?> Find(string secret, CancellationToken cancellation = default)
        => (await database.Query(
            """
            SELECT s.id, s.user_id, s.renewed
            FROM sessions s JOIN users u ON u.id = s.user_id
            WHERE s.id = $id AND u.disabled = 0 AND u.signup = 0
            """,
            row => new Session
            {
                Id = row.GetString(0),
                UserId = row.GetString(1),
                Renewed = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(2)),
            },
            [("$id", Secrets.Hash(secret))],
            cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task<bool> IsSignedIn(string id, CancellationToken cancellation = default)
        => await database.Scalar<long>(
            "SELECT COUNT(*) FROM sessions s JOIN users u ON u.id = s.user_id WHERE s.id = $id AND u.disabled = 0",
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
    public async Task Delete(string id, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM sessions WHERE id = $id", [("$id", id)], cancellation);

    /// <inheritdoc />
    public async Task DeleteAll(string userId, string? except = null, CancellationToken cancellation = default)
        => await database.Execute(
            "DELETE FROM sessions WHERE user_id = $user AND ($except IS NULL OR id <> $except)",
            [("$user", userId), ("$except", except)],
            cancellation);

    private long Now()
        => time.GetUtcNow().ToUnixTimeSeconds();

    private async Task<string> Add(string userId, CancellationToken cancellation)
    {
        string secret = Secrets.New();
        await database.Execute(
            "INSERT INTO sessions(id, user_id, renewed) VALUES($id, $user, $renewed)",
            [("$id", Secrets.Hash(secret)), ("$user", userId), ("$renewed", Now())],
            cancellation);
        return secret;
    }
}
