namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The events of the local worker, sorted by job: the worker drops what has been read, so all that follow jobs read
/// through this.
/// </summary>
internal interface IWorkerFeed
{
    /// <summary>Waits for what happened to a job since it was last asked.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The events, at least one.</returns>
    Task<IReadOnlyList<WorkerEvent>> Next(string jobId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="worker">The local worker.</param>
internal sealed class WorkerFeed(ILocalWorker worker) : IWorkerFeed
{
    private readonly SemaphoreSlim reading = new(1, 1);

    private readonly Dictionary<string, Queue<WorkerEvent>> waiting = [];

    private long seen;

    /// <inheritdoc />
    public async Task<IReadOnlyList<WorkerEvent>> Next(string jobId, CancellationToken cancellation = default)
    {
        while (true)
        {
            await reading.WaitAsync(cancellation);
            try
            {
                if (waiting.TryGetValue(jobId, out Queue<WorkerEvent>? queued) && queued.Count > 0)
                {
                    List<WorkerEvent> taken = [.. queued];
                    queued.Clear();
                    return taken;
                }

                using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                limit.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    foreach (WorkerEvent item in (await worker.Send(new GetEvents { After = seen }, limit.Token)).Events)
                    {
                        seen = Math.Max(seen, item.Number);
                        if (!waiting.TryGetValue(item.JobId, out Queue<WorkerEvent>? queue))
                        {
                            waiting[item.JobId] = queue = new Queue<WorkerEvent>();
                        }

                        queue.Enqueue(item);
                    }
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                }
            }
            finally
            {
                reading.Release();
            }

            await Task.Delay(50, cancellation);
        }
    }
}
