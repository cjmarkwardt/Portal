namespace Markwardt.Portal;

/// <summary>
/// How many codes are made and tried, by account and by IP address. The counts are kept in memory alone, addresses as
/// keyed hashes.
/// </summary>
internal interface ICodeLimits
{
    /// <summary>Counts a new code, when one may be made.</summary>
    /// <param name="account">The account it is for, as a hash.</param>
    /// <param name="address">Where it is asked from.</param>
    /// <returns>Whether it may.</returns>
    bool TakeNew(string account, string address);

    /// <summary>Counts a try of a code, when one may be made.</summary>
    /// <param name="account">The account it is for, as a hash.</param>
    /// <param name="address">Where it is entered from.</param>
    /// <returns>Whether it may.</returns>
    bool TakeTry(string account, string address);
}

/// <inheritdoc />
internal sealed class CodeLimits(IPortalAddresses addresses, TimeProvider time) : ICodeLimits
{
    private readonly TimeSpan hour = TimeSpan.FromHours(1);

    private readonly TimeSpan day = TimeSpan.FromDays(1);

    private readonly Lock counting = new();

    private readonly Dictionary<string, List<DateTimeOffset>> counts = [];

    /// <inheritdoc />
    public bool TakeNew(string account, string address)
    {
        string from = Network(address);

        // The tightest is per account and address together, so that one address alone cannot use up an account's codes.
        return Take(($"new:{account}|{from}", 5, hour), ($"new-from:{from}", 20, hour), ($"new-of:{account}", 20, day));
    }

    /// <inheritdoc />
    public bool TakeTry(string account, string address)
    {
        // Across all addresses an account takes few tries a day, so that 6 digits cannot be guessed from many of them.
        return Take(($"try-from:{Network(address)}", 30, hour), ($"try-of:{account}", 50, day));
    }

    private bool Take(params (string Key, int Most, TimeSpan Window)[] limits)
    {
        DateTimeOffset now = time.GetUtcNow();
        lock (counting)
        {
            foreach ((string key, List<DateTimeOffset> times) in counts.ToList())
            {
                times.RemoveAll(at => now - at >= day);
                if (times.Count == 0)
                {
                    counts.Remove(key);
                }
            }

            if (limits.Any(limit => counts.TryGetValue(limit.Key, out List<DateTimeOffset>? times) && times.Count(at => now - at < limit.Window) >= limit.Most))
            {
                return false;
            }

            foreach ((string key, _, _) in limits)
            {
                if (!counts.TryGetValue(key, out List<DateTimeOffset>? times))
                {
                    counts[key] = times = [];
                }

                times.Add(now);
            }

            return true;
        }
    }

    private string Network(string address)
        => IPAddress.TryParse(address, out IPAddress? parsed) ? addresses.Hash(parsed) : "unknown";
}
