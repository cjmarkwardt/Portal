namespace Markwardt.Portal;

/// <summary>
/// The password links an administrator passes on by hand.
/// </summary>
internal interface ITokenStore
{
    /// <summary>Makes a new token for a user, ending any earlier one.</summary>
    Task<string> Create(string userId, TimeSpan lifetime, CancellationToken cancellation = default);

    /// <summary>Finds whose live token this is.</summary>
    Task<string?> Find(string token, CancellationToken cancellation = default);

    /// <summary>Ends the tokens of a user.</summary>
    Task Delete(string userId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class TokenStore(IDatabase database, TimeProvider time) : ITokenStore
{
    /// <inheritdoc />
    public async Task<string> Create(string userId, TimeSpan lifetime, CancellationToken cancellation = default)
    {
        string token = Secrets.New();
        await Delete(userId, cancellation);
        await database.Execute(
            "INSERT INTO tokens(id, user_id, expires) VALUES($id, $user, $expires)",
            [("$id", Secrets.Hash(token)), ("$user", userId), ("$expires", time.GetUtcNow().Add(lifetime).ToUnixTimeSeconds())],
            cancellation);
        return token;
    }

    /// <inheritdoc />
    public Task<string?> Find(string token, CancellationToken cancellation = default)
        => database.Scalar<string>(
            "SELECT user_id FROM tokens WHERE id = $id AND expires > $now",
            [("$id", Secrets.Hash(token)), ("$now", time.GetUtcNow().ToUnixTimeSeconds())],
            cancellation);

    /// <inheritdoc />
    public async Task Delete(string userId, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM tokens WHERE user_id = $user", [("$user", userId)], cancellation);
}
