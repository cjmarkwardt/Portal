namespace Markwardt.Portal;

/// <summary>
/// Issues and redeems <see cref="AuthorizationCode" />s, which live for a minute.
/// </summary>
internal interface IAuthorizationCodes
{
    /// <summary>Makes a code.</summary>
    string Issue(AuthorizationCode code);

    /// <summary>Takes a code, which then no longer works.</summary>
    AuthorizationCode? Redeem(string code);
}

/// <inheritdoc />
internal sealed class AuthorizationCodes(TimeProvider time) : IAuthorizationCodes
{
    private readonly ConcurrentDictionary<string, (AuthorizationCode Code, DateTimeOffset Expires)> codes = new();

    /// <inheritdoc />
    public string Issue(AuthorizationCode code)
    {
        foreach (string expired in codes.Where(pair => pair.Value.Expires <= time.GetUtcNow()).Select(pair => pair.Key).ToList())
        {
            codes.TryRemove(expired, out _);
        }

        string secret = Secrets.New();
        codes[secret] = (code, time.GetUtcNow().AddMinutes(1));
        return secret;
    }

    /// <inheritdoc />
    public AuthorizationCode? Redeem(string code)
        => codes.TryRemove(code, out (AuthorizationCode Code, DateTimeOffset Expires) found) && found.Expires > time.GetUtcNow() ? found.Code : null;
}
