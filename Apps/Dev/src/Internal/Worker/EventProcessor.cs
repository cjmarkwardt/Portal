namespace Markwardt.Portal.Dev;

/// <summary>Follows what the worker reports, and sends it what waits.</summary>
internal interface IEventProcessor
{
    /// <summary>Waits for one batch of events and takes it in.</summary>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>A task.</returns>
    Task Pump(CancellationToken cancellation = default);

    /// <summary>Sends what waits for a worker that is back.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task.</returns>
    Task Reconcile(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The worker.</param>
/// <param name="outbox">The requests to the worker.</param>
internal sealed class EventProcessor(IStore store, IWorkerClient worker, IOutbox outbox) : IEventProcessor
{
    /// <inheritdoc />
    public async Task Pump(CancellationToken cancellation = default)
    {
        await outbox.Deliver(cancellation);
        long after = await store.Run(() => store.Global.Meta.EventsAfter, cancellation);
        WorkerEvents events = await worker.Send(new GetEvents { After = after }, cancellation);
        if (events.Events.Count > 0)
        {
            // Nothing runs on the server that reports anything to act on; asking again after them lets the worker drop them.
            await store.Run(() => store.Global.Meta.EventsAfter = events.Events.Max(item => item.Number), cancellation);
        }
    }

    /// <inheritdoc />
    public Task Reconcile(CancellationToken cancellation = default)
        => outbox.Flush(cancellation);
}
