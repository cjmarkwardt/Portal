namespace Markwardt.Portal;

/// <summary>
/// The signed-in browsers.
/// </summary>
internal interface ISessionStore
{
    /// <summary>Gets how long a session lasts without being used.</summary>
    TimeSpan Lifetime { get; }

    /// <summary>Starts a portal session and returns the cookie value.</summary>
    Task<string> Create(string userId, CancellationToken cancellation = default);

    /// <summary>Starts an app session under a portal session and returns the cookie value.</summary>
    Task<string> CreateForApp(string userId, string parent, string appId, CancellationToken cancellation = default);

    /// <summary>Finds the live session of a cookie value and keeps it alive.</summary>
    Task<Session?> Find(string secret, CancellationToken cancellation = default);

    /// <summary>Records that the password was just entered.</summary>
    Task Confirm(string id, CancellationToken cancellation = default);

    /// <summary>Ends a session and the app sessions under it.</summary>
    Task Delete(string id, CancellationToken cancellation = default);

    /// <summary>Ends every session of a user, except one portal session and its app sessions.</summary>
    Task DeleteAll(string userId, string? except = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class SessionStore(IDatabase database, TimeProvider time) : ISessionStore
{
    /// <inheritdoc />
    public TimeSpan Lifetime { get; } = TimeSpan.FromDays(14);

    /// <inheritdoc />
    public async Task<string> Create(string userId, CancellationToken cancellation = default)
    {
        await database.Execute("DELETE FROM sessions WHERE parent IS NULL AND expires <= $now", [("$now", Now())], cancellation);
        return await Add(userId, null, null, Now(), cancellation);
    }

    /// <inheritdoc />
    public Task<string> CreateForApp(string userId, string parent, string appId, CancellationToken cancellation = default)
        => Add(userId, parent, appId, 0, cancellation);

    /// <inheritdoc />
    public async Task<Session?> Find(string secret, CancellationToken cancellation = default)
    {
        string id = Secrets.Hash(secret);
        long now = Now();

        // An app session lives exactly as long as the portal session above it, and using an app keeps that one alive.
        (Session Session, long Expires)? found = (await database.Query(
            """
            SELECT s.id, s.user_id, s.parent, s.app_id, s.confirmed, r.expires
            FROM sessions s JOIN sessions r ON r.id = IFNULL(s.parent, s.id) JOIN users u ON u.id = s.user_id
            WHERE s.id = $id AND r.expires > $now AND u.disabled = 0
            """,
            row => ((Session, long)?)(
                new Session
                {
                    Id = row.GetString(0),
                    UserId = row.GetString(1),
                    Parent = row.IsDBNull(2) ? null : row.GetString(2),
                    AppId = row.IsDBNull(3) ? null : row.GetString(3),
                    Confirmed = DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(4)),
                },
                row.GetInt64(5)),
            [("$id", id), ("$now", now)],
            cancellation)).FirstOrDefault();

        if (found is not { } match)
        {
            return null;
        }

        long wanted = now + (long)Lifetime.TotalSeconds;
        if (wanted - match.Expires > 3600)
        {
            await database.Execute("UPDATE sessions SET expires = $expires WHERE id = $id", [("$id", match.Session.RootId), ("$expires", wanted)], cancellation);
        }

        return match.Session;
    }

    /// <inheritdoc />
    public async Task Confirm(string id, CancellationToken cancellation = default)
        => await database.Execute("UPDATE sessions SET confirmed = $now WHERE id = $id", [("$id", id), ("$now", Now())], cancellation);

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

    private async Task<string> Add(string userId, string? parent, string? appId, long confirmed, CancellationToken cancellation)
    {
        string secret = Secrets.New();
        await database.Execute(
            "INSERT INTO sessions(id, user_id, parent, app_id, expires, confirmed) VALUES($id, $user, $parent, $app, $expires, $confirmed)",
            [("$id", Secrets.Hash(secret)), ("$user", userId), ("$parent", parent), ("$app", appId), ("$expires", Now() + (long)Lifetime.TotalSeconds), ("$confirmed", confirmed)],
            cancellation);
        return secret;
    }
}
