namespace Markwardt.Portal.Dev;

/// <summary>Keeps the worker configured and takes in what it reports.</summary>
/// <param name="store">The state.</param>
/// <param name="outbox">The requests to the worker.</param>
/// <param name="events">Handles the reports.</param>
/// <param name="imports">The products being imported.</param>
/// <param name="people">The users.</param>
/// <param name="behind">Counts how far changes are behind.</param>
/// <param name="logger">Reports failures.</param>
internal sealed class WorkerService(IStore store, IOutbox outbox, IEventProcessor events, IImports imports, IPeople people, IBehind behind, ILogger<WorkerService> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        bool isReconciled = false;
        Task counting = Task.CompletedTask;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await people.Refresh(cancellation: stoppingToken);
                if (!isReconciled)
                {
                    await imports.Recover(stoppingToken);
                    await store.Run(Configure, stoppingToken);
                    await events.Reconcile(stoppingToken);
                    isReconciled = true;

                    // Opening a suite can take long, which must not hold up following the worker.
                    if (counting.IsCompleted)
                    {
                        counting = behind.CountAll(stoppingToken);
                    }
                }

                await events.Pump(stoppingToken);

                // The worker holds the request until there is something to say; one that does not must not make a busy loop.
                await Task.Delay(TimeSpan.FromMilliseconds(100), stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                if (exception is not DevException)
                {
                    logger.LogError(exception, "Following the worker failed.");
                }

                // It may have been restarted, so what it holds is asked again.
                isReconciled = false;
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        await counting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private void Configure()
        => outbox.Add(store.Global.Meta.Settings.ToWorker());
}
