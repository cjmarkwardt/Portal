namespace Markwardt.Portal.Dev;

/// <summary>
/// The addresses accounts use suites from, which a ban refuses; only within <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IVisits
{
    /// <summary>Notes that a request was let into a suite, keeping the latest few addresses of its account.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="caller">Who asks.</param>
    void Note(SuiteState suite, Caller caller);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
/// <param name="time">The clock.</param>
internal sealed class Visits(IAccess access, TimeProvider time) : IVisits
{
    private readonly int most = 5;

    // Not on every request, which would save the suite and have every page read again, without end with two addresses.
    private readonly TimeSpan every = TimeSpan.FromHours(1);

    /// <inheritdoc />
    public void Note(SuiteState suite, Caller caller)
    {
        if (caller is not { Id: { } userId, Address: { } address } || access.IsRefused(suite.Data, userId))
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
}
