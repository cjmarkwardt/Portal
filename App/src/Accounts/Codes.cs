namespace Markwardt.Portal;

/// <summary>
/// The mailed codes: 6 digits that last a short while, allow a few tries and work only with the secret given to the
/// browser that asked. Only hashes are stored. A code asked for where there is nothing to mail, such as for an address
/// without an account, is stored and tried like any other, so that nothing tells the two apart.
/// </summary>
internal interface ICodes
{
    /// <summary>Gets how long a code works.</summary>
    TimeSpan Lifetime { get; }

    /// <summary>
    /// Makes a code for a browser, ending the one it had for the same purpose, and counts it against the limits of the
    /// account and the address.
    /// </summary>
    /// <param name="purpose">What it is for.</param>
    /// <param name="account">What the limits count it under, whether or not there is such an account.</param>
    /// <param name="address">Where it is asked from.</param>
    /// <param name="previous">The secret the browser had for this purpose.</param>
    /// <param name="subject">What the code is about, or <see langword="null" /> for one that nothing is mailed for and that no entry matches.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The browser's secret and the code, the latter only to be mailed to the subject.</returns>
    /// <exception cref="PortalException">Too many codes were asked for.</exception>
    Task<IssuedCode> Issue(CodePurpose purpose, string account, string address, string? previous, CodeSubject? subject, CancellationToken cancellation = default);

    /// <summary>Takes a code a browser entered, which works once, and returns what it is about.</summary>
    /// <param name="purpose">What it is for.</param>
    /// <param name="secret">The browser's secret.</param>
    /// <param name="code">What was entered.</param>
    /// <param name="address">Where it is entered from.</param>
    /// <param name="session">The sign-in it was asked from, when it takes one.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What it is about.</returns>
    /// <exception cref="PortalException">The code is wrong, no longer works, or there were too many tries.</exception>
    Task<CodeSubject> Take(CodePurpose purpose, string? secret, string code, string address, string? session = null, CancellationToken cancellation = default);

    /// <summary>
    /// Ends the codes about an account. What was stored is kept and answers like a code nothing was mailed for, so that
    /// ending them does not tell that there was an account.
    /// </summary>
    Task End(string userId, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Codes(IDatabase database, ICodeLimits limits, TimeProvider time) : ICodes
{
    private readonly int tries = 5;

    private readonly string gone = "That code no longer works. Ask for a new one.";

    private readonly string wrong = "That code is wrong.";

    /// <inheritdoc />
    public TimeSpan Lifetime { get; } = TimeSpan.FromMinutes(10);

    /// <inheritdoc />
    public async Task<IssuedCode> Issue(CodePurpose purpose, string account, string address, string? previous, CodeSubject? subject, CancellationToken cancellation = default)
    {
        string key = Account(account);
        if (!limits.TakeNew(key, address))
        {
            throw new PortalException("Too many codes were asked for. Try again later.");
        }

        string secret = Secrets.New();
        string code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);

        // Where nothing is mailed, what is stored is the hash of nothing anyone can enter.
        string hash = subject is null ? Secrets.Hash(Secrets.New()) : Hash(secret, code);
        await database.Batch(
            [
                ("DELETE FROM codes WHERE expires <= $now OR id = $previous", [("$now", Now()), ("$previous", previous is null ? string.Empty : Id(purpose, previous))]),
                (
                    "INSERT INTO codes(id, account, hash, user_id, email, session_id, tries, expires) VALUES($id, $account, $hash, $user, $email, $session, 0, $expires)",
                    [
                        ("$id", Id(purpose, secret)), ("$account", key), ("$hash", hash), ("$user", subject?.UserId), ("$email", subject?.Email),
                        ("$session", subject?.Session), ("$expires", Now() + (long)Lifetime.TotalSeconds),
                    ]
                ),
            ],
            cancellation);
        return new IssuedCode { Secret = secret, Code = code };
    }

    /// <inheritdoc />
    public async Task<CodeSubject> Take(CodePurpose purpose, string? secret, string code, string address, string? session = null, CancellationToken cancellation = default)
    {
        if (string.IsNullOrEmpty(secret))
        {
            throw new PortalException(gone);
        }

        string id = Id(purpose, secret);
        (string Account, string Hash, CodeSubject Subject)? found = (await database.Query(
            "SELECT account, hash, user_id, email, session_id FROM codes WHERE id = $id AND expires > $now AND tries < $tries",
            row => ((string, string, CodeSubject)?)(row.GetString(0), row.GetString(1), new CodeSubject
            {
                UserId = row.IsDBNull(2) ? string.Empty : row.GetString(2),
                Email = row.IsDBNull(3) ? null : row.GetString(3),
                Session = row.IsDBNull(4) ? null : row.GetString(4),
            }),
            [("$id", id), ("$now", Now()), ("$tries", tries)],
            cancellation)).FirstOrDefault();
        if (found is not var (account, hash, subject))
        {
            throw new PortalException(gone);
        }

        if (!limits.TakeTry(account, address))
        {
            throw new PortalException("Too many tries. Try again later.");
        }

        // Counted before it is compared, so that many made at once cannot all pass.
        if (await database.Execute("UPDATE codes SET tries = tries + 1 WHERE id = $id AND tries < $tries", [("$id", id), ("$tries", tries)], cancellation) == 0)
        {
            throw new PortalException(gone);
        }

        string entered = string.Concat((code ?? string.Empty).Where(character => !char.IsWhiteSpace(character)));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(secret, entered)), Encoding.ASCII.GetBytes(hash))
            || (subject.Session is not null && subject.Session != session))
        {
            throw new PortalException(wrong);
        }

        // Only one of two who enter it at once gets it.
        return await database.Execute("DELETE FROM codes WHERE id = $id", [("$id", id)], cancellation) == 1 ? subject : throw new PortalException(gone);
    }

    /// <inheritdoc />
    public async Task End(string userId, CancellationToken cancellation = default)
        => await database.Execute(
            "UPDATE codes SET hash = $hash, user_id = NULL, email = NULL, session_id = NULL WHERE user_id = $user",
            [("$hash", Secrets.Hash(Secrets.New())), ("$user", userId)],
            cancellation);

    private string Id(CodePurpose purpose, string secret)
        => Secrets.Hash($"{purpose}:{secret}");

    // With the browser's secret, which is not stored, so that the database alone does not give away a code of so few digits.
    private string Hash(string secret, string code)
        => Secrets.Hash($"{secret}:{code}");

    private string Account(string account)
        => Secrets.Hash(account.Trim().ToUpperInvariant());

    private long Now()
        => time.GetUtcNow().ToUnixTimeSeconds();
}
