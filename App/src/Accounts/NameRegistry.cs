namespace Markwardt.Portal;

/// <summary>
/// Which display names are taken: those of accounts, and those held for a while for a sign-up that made no account
/// because its address has one, so that whether a name becomes taken tells nothing about the address.
/// </summary>
internal interface INameRegistry
{
    /// <summary>Tells whether another has a name.</summary>
    /// <param name="name">The name.</param>
    /// <param name="userId">The account that asks for it, which may keep its own.</param>
    /// <param name="email">The address it is asked for, whose unconfirmed account and held name it replaces.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Whether it is taken.</returns>
    Task<bool> IsTaken(string name, string? userId = null, string? email = null, CancellationToken cancellation = default);

    /// <summary>Holds a name for an address for as long as an unconfirmed account would, in place of the one it held.</summary>
    Task Hold(string email, string name, CancellationToken cancellation = default);

    /// <summary>Gives up the name held for an address, and those whose time is up.</summary>
    Task Release(string email, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class NameRegistry(IUserStore users, IDatabase database, TimeProvider time) : INameRegistry
{
    /// <inheritdoc />
    public async Task<bool> IsTaken(string name, string? userId = null, string? email = null, CancellationToken cancellation = default)
    {
        string key = PersonName.Key(name);
        DateTimeOffset now = time.GetUtcNow();
        if ((await users.Named(key, now - AccountRules.UnconfirmedLifetime, cancellation))
            .Any(user => user.Id != userId && !(user.IsUnconfirmed && !user.IsDisabled && string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))))
        {
            return true;
        }

        return await database.Scalar<long>(
            "SELECT COUNT(*) FROM name_holds WHERE name_key = $key AND expires > $now AND email <> $email",
            [("$key", key), ("$now", now.ToUnixTimeSeconds()), ("$email", email ?? string.Empty)],
            cancellation) > 0;
    }

    /// <inheritdoc />
    public async Task Hold(string email, string name, CancellationToken cancellation = default)
        => await database.Execute(
            "INSERT INTO name_holds(email, name_key, expires) VALUES($email, $key, $expires) ON CONFLICT(email) DO UPDATE SET name_key = excluded.name_key, expires = excluded.expires",
            [("$email", email), ("$key", PersonName.Key(name)), ("$expires", time.GetUtcNow().Add(AccountRules.UnconfirmedLifetime).ToUnixTimeSeconds())],
            cancellation);

    /// <inheritdoc />
    public async Task Release(string email, CancellationToken cancellation = default)
        => await database.Execute(
            "DELETE FROM name_holds WHERE email = $email OR expires <= $now",
            [("$email", email), ("$now", time.GetUtcNow().ToUnixTimeSeconds())],
            cancellation);
}
