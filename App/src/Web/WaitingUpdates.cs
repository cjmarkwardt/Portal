namespace Markwardt.Portal;

/// <summary>
/// The updates that take effect at the next restart.
/// </summary>
internal interface IWaitingUpdates
{
    /// <summary>Lists them.</summary>
    Task<IReadOnlyList<WaitingUpdate>> List(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class WaitingUpdates(IAppStore apps, IPortalUpdater updater) : IWaitingUpdates
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<WaitingUpdate>> List(CancellationToken cancellation = default)
    {
        List<WaitingUpdate> waiting = [.. (await apps.List(cancellation))
            .Where(app => app.PendingVersion is not null)
            .Select(app => new WaitingUpdate { Name = $"{app.Manifest.Name} {app.PendingVersion}", Module = app.Id })];
        if (updater.Queued is { } version)
        {
            waiting.Add(new WaitingUpdate { Name = $"Portal {version}" });
        }

        return waiting;
    }
}
