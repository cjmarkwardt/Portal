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
    private readonly int attempts = 5;

    private readonly TimeSpan pause = TimeSpan.FromSeconds(1);

    private readonly SemaphoreSlim reading = new(1, 1);

    private readonly Dictionary<string, Queue<WorkerEvent>> waiting = [];

    private long seen;

    private int failures;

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

                    failures = 0;
                }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                {
                }
                catch (Exception exception) when (exception is IOException or HttpRequestException && ++failures < attempts)
                {
                    // Asked again, a worker that stopped is started again and takes its jobs up.
                    await Task.Delay(pause, cancellation);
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

/// <summary>Shorthands for following the local worker.</summary>
internal static class WorkerFeedExtensions
{
    extension(IWorkerFeed feed)
    {
        /// <summary>Asks the worker a question, and meanwhile tells when it waits for the model and passes on what the AI asks of journals.</summary>
        /// <param name="worker">The worker.</param>
        /// <param name="question">The question.</param>
        /// <param name="engine">The engine asked; only a model server that takes one prompt at a time has questions wait.</param>
        /// <param name="jobId">What the question names itself by.</param>
        /// <param name="tell">Is told what it waits for, or null once it no longer does.</param>
        /// <param name="pass">Passes on a call about journals, or null where the AI has none.</param>
        /// <param name="cancellation">Gives it up.</param>
        /// <returns>The answer.</returns>
        public async Task<EngineAnswer> Ask(IWorkerCalls worker, IRequest<EngineAnswer> question, EngineSpec engine, string jobId, Func<string?, CancellationToken, Task> tell, Func<JournalCall, CancellationToken, Task>? pass = null, CancellationToken cancellation = default)
        {
            if (pass is null && engine is not { Provider: ProviderKind.Local, IsOnePromptAtATime: true })
            {
                return await worker.Send(question, cancellation);
            }

            using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            Task following = feed.Follow(jobId, tell, pass, ended.Token);
            try
            {
                return await worker.Send(question, cancellation);
            }
            finally
            {
                await ended.CancelAsync();
                await following.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        private async Task Follow(string jobId, Func<string?, CancellationToken, Task> tell, Func<JournalCall, CancellationToken, Task>? pass, CancellationToken cancellation)
        {
            List<Task> passing = [];
            try
            {
                while (true)
                {
                    foreach (WorkerEvent item in await feed.Next(jobId, cancellation))
                    {
                        if (item.Journal is { } call)
                        {
                            passing.Add(pass?.Invoke(call, cancellation) ?? Task.CompletedTask);
                            continue;
                        }

                        try
                        {
                            await tell(item.Kind == WorkerEventKind.Queued ? item.Text : null, cancellation);
                        }
                        catch (HttpRequestException)
                        {
                            // The next word, or the answer, makes up for one that did not arrive.
                        }
                    }
                }
            }
            finally
            {
                await Task.WhenAll(passing).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }
}
