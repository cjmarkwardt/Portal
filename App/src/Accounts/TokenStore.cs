namespace Markwardt.Portal;

/// <summary>
/// The mailed and hand-made links: those that set a password, and those that confirm a new account.
/// </summary>
internal interface ITokenStore
{
    /// <summary>Makes a new token for a user, ending any earlier one of its kind.</summary>
    Task<string> Create(string userId, TokenKind kind, TimeSpan lifetime, CancellationToken cancellation = default);

    /// <summary>Finds whose live token of a kind this is.</summary>
    Task<string?> Find(string token, TokenKind kind, CancellationToken cancellation = default);

    /// <summary>Ends the tokens of a user, of one kind or all.</summary>
    Task Delete(string userId, TokenKind? kind = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class TokenStore(IDatabase database, TimeProvider time) : ITokenStore
{
    /// <inheritdoc />
    public async Task<string> Create(string userId, TokenKind kind, TimeSpan lifetime, CancellationToken cancellation = default)
    {
        string token = Secrets.New();
        await Delete(userId, kind, cancellation);
        await database.Execute(
            "INSERT INTO tokens(id, user_id, expires, kind) VALUES($id, $user, $expires, $kind)",
            [("$id", Secrets.Hash(token)), ("$user", userId), ("$expires", time.GetUtcNow().Add(lifetime).ToUnixTimeSeconds()), ("$kind", Stored(kind))],
            cancellation);
        return token;
    }

    /// <inheritdoc />
    public Task<string?> Find(string token, TokenKind kind, CancellationToken cancellation = default)
        => database.Scalar<string>(
            "SELECT user_id FROM tokens WHERE id = $id AND kind = $kind AND expires > $now",
            [("$id", Secrets.Hash(token)), ("$kind", Stored(kind)), ("$now", time.GetUtcNow().ToUnixTimeSeconds())],
            cancellation);

    /// <inheritdoc />
    public async Task Delete(string userId, TokenKind? kind = null, CancellationToken cancellation = default)
        => await database.Execute(
            "DELETE FROM tokens WHERE user_id = $user AND ($kind IS NULL OR kind = $kind)",
            [("$user", userId), ("$kind", kind is { } only ? Stored(only) : null)],
            cancellation);

    // Those of earlier portals have no kind, and all of them set a password.
    private string Stored(TokenKind kind)
        => kind == TokenKind.Confirm ? "confirm" : string.Empty;
}
