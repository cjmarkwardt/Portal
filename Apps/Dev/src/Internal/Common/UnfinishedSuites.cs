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
/// <param name="time">The clock.</param>
internal sealed class UnfinishedSuites(IStore store, IOutbox outbox, ISuiteFolders folders, TimeProvider time) : IUnfinishedSuites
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
        string id = suite.Id;
        string name = suite.Data.Name;
        outbox.Add(new DeleteSuiteData { Suite = suite.Ref });

        foreach (NotificationData notification in store.Global.Notifications.Where(item => item.Url == $"suites/{suite.Id}").ToList())
        {
            store.Global.Notifications.Remove(notification.Id);
        }

        store.Remove(id);

        // Noted, so that backups made of it meanwhile are removed in time.
        store.Global.DeletedSuites.Remove(id);
        store.Global.DeletedSuites.Add(new() { Id = id, Name = name, Time = time.GetUtcNow() });
        store.Defer(async cancellation =>
        {
            // The worker's data goes first, so that the folder is empty.
            await outbox.Flush(cancellation);
            await folders.Delete(id, cancellation);
        });
    }
}
