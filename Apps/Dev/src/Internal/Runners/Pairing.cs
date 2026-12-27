namespace Markwardt.Portal.Dev;

/// <summary>Short-lived codes that let a runner sign in as the one who asked.</summary>
internal interface IPairing
{
    /// <summary>Makes a code for a user, which replaces any they had.</summary>
    /// <param name="userId">The user.</param>
    /// <returns>The code.</returns>
    string Create(string userId);

    /// <summary>Uses up a code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>Who asked for it, or null if it is not a code in force.</returns>
    string? Redeem(string code);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class Pairing(TimeProvider time) : IPairing
{
    private readonly TimeSpan life = TimeSpan.FromMinutes(10);
    private readonly string alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    private readonly ConcurrentDictionary<string, (string UserId, DateTimeOffset Until)> codes = new(StringComparer.OrdinalIgnoreCase);

    /// <inheritdoc />
    public string Create(string userId)
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach ((string old, (string owner, DateTimeOffset until)) in codes)
        {
            if (owner == userId || until < now)
            {
                codes.TryRemove(old, out _);
            }
        }

        string code = RandomNumberGenerator.GetString(alphabet, 10);
        codes[code] = (userId, now + life);
        return code;
    }

    /// <inheritdoc />
    public string? Redeem(string code)
        => codes.TryRemove(code.Trim(), out (string UserId, DateTimeOffset Until) entry) && entry.Until >= time.GetUtcNow() ? entry.UserId : null;
}
