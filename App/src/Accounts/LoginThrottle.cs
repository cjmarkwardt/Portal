namespace Markwardt.Portal;

/// <summary>
/// Slows down guessing: too many failures from one address, or for one account, block further attempts for a while.
/// </summary>
internal interface ILoginThrottle
{
    /// <summary>Tells whether an attempt may be made.</summary>
    bool IsAllowed(string email, string address);

    /// <summary>Counts a failed attempt.</summary>
    void Fail(string email, string address);

    /// <summary>Forgets the failures of an account from an address after it signed in.</summary>
    void Succeed(string email, string address);
}

/// <inheritdoc />
internal sealed class LoginThrottle(TimeProvider time) : ILoginThrottle
{
    private readonly ConcurrentDictionary<string, List<DateTimeOffset>> failures = new();

    private readonly ConcurrentDictionary<string, bool> familiar = new();

    private readonly TimeSpan window = TimeSpan.FromMinutes(15);

    private DateTimeOffset pruned = time.GetUtcNow();

    /// <inheritdoc />
    public bool IsAllowed(string email, string address)
    {
        (string Key, int Most)[] limits = Limits(email, address);

        // An address that has signed in to the account before is not held up by what strangers elsewhere try.
        return limits.Take(familiar.ContainsKey(limits[0].Key) ? 2 : 3).All(limit => Count(limit.Key) < limit.Most);
    }

    /// <inheritdoc />
    public void Fail(string email, string address)
    {
        Prune();
        foreach ((string key, _) in Limits(email, address))
        {
            List<DateTimeOffset> times = failures.GetOrAdd(key, _ => []);
            lock (times)
            {
                times.Add(time.GetUtcNow());
            }
        }
    }

    /// <inheritdoc />
    public void Succeed(string email, string address)
    {
        string key = Limits(email, address)[0].Key;
        familiar[key] = true;
        failures.TryRemove(key, out _);
    }

    // The tight limit is per account and address together, so a stranger guessing cannot lock the owner out.
    // Accounts are kept as hashes, so that what a stranger types takes no more memory than it should.
    private (string Key, int Most)[] Limits(string email, string address)
    {
        string account = Secrets.Hash(email.Trim().ToUpperInvariant());
        string from = Network(address);
        return [($"both:{account}|{from}", 5), ($"address:{from}", 30), ($"account:{account}", 50)];
    }

    // One subscriber commonly holds a whole /64 of IPv6 addresses.
    private string Network(string address)
        => IPAddress.TryParse(address, out IPAddress? parsed) && parsed.AddressFamily == AddressFamily.InterNetworkV6 && !parsed.IsIPv4MappedToIPv6
            ? Convert.ToHexString(parsed.GetAddressBytes(), 0, 8)
            : address;

    private void Prune()
    {
        if (time.GetUtcNow() - pruned < window && failures.Count < 10000)
        {
            return;
        }

        pruned = time.GetUtcNow();
        foreach (string key in failures.Keys.Where(key => Count(key) == 0).ToList())
        {
            failures.TryRemove(key, out _);
        }
    }

    private int Count(string key)
    {
        if (!failures.TryGetValue(key, out List<DateTimeOffset>? times))
        {
            return 0;
        }

        lock (times)
        {
            times.RemoveAll(at => time.GetUtcNow() - at > window);
            return times.Count;
        }
    }
}
