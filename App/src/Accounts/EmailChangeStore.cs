namespace Markwardt.Portal;

/// <summary>
/// The new addresses that wait to be confirmed.
/// </summary>
internal interface IEmailChangeStore
{
    /// <summary>Makes a token that confirms an address, ending any earlier one of the user.</summary>
    Task<string> Create(string userId, string email, CancellationToken cancellation = default);

    /// <summary>Finds what a live token confirms.</summary>
    Task<EmailChange?> Find(string token, CancellationToken cancellation = default);

    /// <summary>Ends every token of a user.</summary>
    Task Delete(string userId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class EmailChangeStore(IDatabase database, TimeProvider time) : IEmailChangeStore
{
    private readonly TimeSpan lifetime = TimeSpan.FromDays(1);

    /// <inheritdoc />
    public async Task<string> Create(string userId, string email, CancellationToken cancellation = default)
    {
        string token = Secrets.New();
        await Delete(userId, cancellation);
        await database.Execute(
            "INSERT INTO email_changes(id, user_id, email, expires) VALUES($id, $user, $email, $expires)",
            [("$id", Secrets.Hash(token)), ("$user", userId), ("$email", email), ("$expires", time.GetUtcNow().Add(lifetime).ToUnixTimeSeconds())],
            cancellation);
        return token;
    }

    /// <inheritdoc />
    public async Task<EmailChange?> Find(string token, CancellationToken cancellation = default)
        => (await database.Query(
            "SELECT user_id, email FROM email_changes WHERE id = $id AND expires > $now",
            row => new EmailChange(row.GetString(0), row.GetString(1)),
            [("$id", Secrets.Hash(token)), ("$now", time.GetUtcNow().ToUnixTimeSeconds())],
            cancellation)).FirstOrDefault();

    /// <inheritdoc />
    public async Task Delete(string userId, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM email_changes WHERE user_id = $user", [("$user", userId)], cancellation);
}
