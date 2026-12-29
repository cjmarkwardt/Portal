namespace Markwardt.Portal.Dev;

/// <summary>
/// Single product suites left with neither a product nor an import of one, which are not kept.
/// </summary>
internal interface IUnfinishedSuites
{
    /// <summary>Notes that a suite's product is being made by a request under way.</summary>
    /// <param name="suiteId">The suite.</param>
    void Begin(string suiteId);

    /// <summary>Notes that the request is over.</summary>
    /// <param name="suiteId">The suite.</param>
    void End(string suiteId);

    /// <summary>Removes the suites left without a product by a restart; only within <see cref="IStore.Run{T}" />.</summary>
    void Sweep();

    /// <summary>Removes a suite that got no product, with its folder and what was notified of it; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    void Discard(SuiteState suite);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="folders">The suite folders.</param>
internal sealed class UnfinishedSuites(IStore store, IOutbox outbox, ISuiteFolders folders) : IUnfinishedSuites
{
    private readonly ConcurrentDictionary<string, bool> making = new();

    /// <inheritdoc />
    public void Begin(string suiteId)
        => making[suiteId] = true;

    /// <inheritdoc />
    public void End(string suiteId)
        => making.TryRemove(suiteId, out _);

    /// <inheritdoc />
    public void Sweep()
    {
        foreach (SuiteState suite in store.Suites.Where(suite => suite.Data.IsSingle && !suite.Products.Any() && !suite.Imports.Any() && !making.ContainsKey(suite.Id)).ToList())
        {
            Discard(suite);
        }
    }

    /// <inheritdoc />
    public void Discard(SuiteState suite)
    {
        string location = suite.Location;
        outbox.Add(new DeleteSuiteData { Suite = suite.Ref });

        foreach (NotificationData notification in store.Global.Notifications.Where(item => item.Url == $"suites/{suite.Id}").ToList())
        {
            store.Global.Notifications.Remove(notification.Id);
        }

        store.Remove(suite.Id);
        store.Defer(async cancellation =>
        {
            // The worker's data goes first, so that the folder is empty.
            await outbox.Flush(cancellation);
            folders.Delete(location);
        });
    }
}
