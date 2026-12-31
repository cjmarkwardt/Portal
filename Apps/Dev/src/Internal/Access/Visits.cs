namespace Markwardt.Portal.Dev;

/// <summary>
/// Who visits suites, and the addresses accounts use them from, which a ban refuses; only within
/// <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IVisits
{
    /// <summary>
    /// Notes that a request was let into a suite: its account tracks the suite from then on, and the hash of its
    /// address is kept for a while.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="caller">Who asks.</param>
    void Note(SuiteState suite, Caller caller);

    /// <summary>Forgets what is older than it is kept: addresses accounts used, and bans on addresses.</summary>
    /// <param name="suite">The suite.</param>
    void Expire(SuiteState suite);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
/// <param name="time">The clock.</param>
internal sealed class Visits(IAccess access, TimeProvider time) : IVisits
{
    private readonly int most = 50;
    private readonly TimeSpan kept = TimeSpan.FromDays(30);
    private readonly TimeSpan banned = TimeSpan.FromDays(90);

    // Not on every request, which would save the suite and have every page read again, without end with two addresses.
    private readonly TimeSpan every = TimeSpan.FromHours(1);

    /// <inheritdoc />
    public void Note(SuiteState suite, Caller caller)
    {
        if (caller.Id is not { } userId || access.IsRefused(suite.Data, userId))
        {
            return;
        }

        suite.Data.TrackerIds.Add(userId);
        if (caller.Address is not { } address)
        {
            return;
        }

        DateTimeOffset now = time.GetUtcNow();
        if (!suite.Data.UsedAddresses.TryGetValue(userId, out Dictionary<string, DateTimeOffset>? used))
        {
            suite.Data.UsedAddresses[userId] = used = new();
        }

        if (used.TryGetValue(address, out DateTimeOffset seen) && now - seen < every)
        {
            return;
        }

        used[address] = now;
        foreach (string old in used.OrderByDescending(item => item.Value).Skip(most).Select(item => item.Key).ToList())
        {
            used.Remove(old);
        }
    }

    /// <inheritdoc />
    public void Expire(SuiteState suite)
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach ((string userId, Dictionary<string, DateTimeOffset> used) in suite.Data.UsedAddresses.ToList())
        {
            foreach (string old in used.Where(item => item.Value <= now - kept).Select(item => item.Key).ToList())
            {
                used.Remove(old);
            }

            if (used.Count == 0)
            {
                suite.Data.UsedAddresses.Remove(userId);
            }
        }

        foreach (string hash in suite.Data.AddressBans.Where(item => item.Value.Banned <= now - banned).Select(item => item.Key).ToList())
        {
            suite.Data.AddressBans.Remove(hash);
        }
    }
}
