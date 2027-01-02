namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Brings the states a job works on from Dev: only what differs from those that are there, and of a large file only what
/// had not arrived when it was cut off.
/// </summary>
internal interface IStateFetcher
{
    /// <summary>Has a place hold a state with all its files.</summary>
    /// <param name="client">Talks to Dev.</param>
    /// <param name="jobId">The job it is for.</param>
    /// <param name="state">The state.</param>
    /// <param name="place">Where it goes.</param>
    /// <param name="reporter">Told how far it is.</param>
    /// <param name="cancellation">Cancels the fetch.</param>
    /// <returns>A task that completes once it does.</returns>
    Task Bring(IDevClient client, string jobId, SourceState state, IStatePlace place, IJobReporter? reporter = null, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="protocol">Speaks with git.</param>
internal sealed class StateFetcher(IPackProtocol protocol) : IStateFetcher
{
    // Large files are few and each is a while under way; several at once make up for the way there and back.
    private readonly int atOnce = 4;

    private readonly int attempts = 4;

    /// <inheritdoc />
    public async Task Bring(IDevClient client, string jobId, SourceState state, IStatePlace place, IJobReporter? reporter = null, CancellationToken cancellation = default)
    {
        StateFound found = await place.Find(state, cancellation);
        for (int attempt = 1; !found.IsPresent; attempt++)
        {
            Progress progress = new(reporter, $"Downloading {state.Name}", null);
            try
            {
                byte[] request = protocol.Ask(state.Commit, found.Commits);
                await client.Read($"{DevRoutes.RunnerFetch}{jobId}/{state.ProductId}", request, 0, async (answer, token) =>
                {
                    await using Stream pack = await protocol.Open(new CountedStream(answer, progress.Add), token);
                    await place.Take(state, pack, token);
                }, cancellation);
            }
            catch (Exception exception) when (attempt < attempts && IsPassing(exception))
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellation);
            }

            found = await place.Find(state, cancellation);
            if (!found.IsPresent && attempt >= attempts)
            {
                throw new IOException($"The files of {state.Name} did not arrive.");
            }
        }

        if (found.Missing.Count == 0)
        {
            return;
        }

        long total = found.Missing.Sum(part => part.Content.Size);
        Progress files = new(reporter, "Downloading large files", total);
        files.Add(found.Missing.Sum(part => part.Received));
        for (int attempt = 1; found.Missing.Count > 0; attempt++)
        {
            try
            {
                await Parallel.ForEachAsync(found.Missing, new ParallelOptions { MaxDegreeOfParallelism = atOnce, CancellationToken = cancellation }, async (part, token) =>
                {
                    // All of it may be there, unchecked, when only the last answer was lost.
                    long offset = part.Received < part.Content.Size ? part.Received : 0;
                    await client.Read($"{DevRoutes.RunnerLfs}{jobId}/{state.ProductId}/{part.Content.Id}", null, offset, (bytes, inner) => place.Take(state, part.Content, offset, new CountedStream(bytes, files.Add), inner), token);
                });
            }
            catch (Exception exception) when (IsPassing(exception))
            {
                StateFound now = await place.Find(state, cancellation);

                // One that gets further each time goes on however often it is cut off.
                if (Left(now) < Left(found))
                {
                    attempt = 1;
                }
                else if (attempt >= attempts)
                {
                    throw;
                }

                files.Reset(total - Left(now));
                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellation);
            }

            found = await place.Find(state, cancellation);
        }
    }

    private long Left(StateFound found)
        => found.Missing.Sum(part => part.Content.Size - part.Received);

    private bool IsPassing(Exception exception)
        => exception is IOException or HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError };

    private sealed class Progress(IJobReporter? reporter, string doing, long? total)
    {
        private readonly Lock gate = new();

        private long received;

        public void Add(long bytes)
        {
            lock (gate)
            {
                received += bytes;
                Show();
            }
        }

        public void Reset(long bytes)
        {
            lock (gate)
            {
                received = bytes;
                Show();
            }
        }

        private void Show()
            => reporter?.Show(total is { } all ? $"{doing}: {Size(received)} of {Size(all)}" : $"{doing}: {Size(received)}", total is > 0 ? (int)Math.Clamp(received * 100 / total.Value, 0, 100) : null);

        private string Size(long bytes)
            => bytes < 1024 * 1024 ? $"{bytes / 1024} KB" : $"{bytes / (1024 * 1024)} MB";
    }
}

/// <summary>Brings all a job works on.</summary>
internal static class StateFetcherExtensions
{
    extension(IStateFetcher fetcher)
    {
        /// <summary>Has a suite of the local worker hold every state of a job.</summary>
        /// <param name="worker">The local worker.</param>
        /// <param name="suite">The suite.</param>
        /// <param name="client">Talks to Dev.</param>
        /// <param name="jobId">The job.</param>
        /// <param name="states">The states.</param>
        /// <param name="cancellation">Cancels the fetch.</param>
        /// <returns>The states, as the worker is told of them.</returns>
        public async Task<IReadOnlyList<ProductSource>> Bring(ILocalWorker worker, SuiteRef suite, IDevClient client, string jobId, IReadOnlyList<SourceState> states, CancellationToken cancellation = default)
        {
            await using JobReporter reporter = new(client, jobId);
            SuitePlace place = new(worker, suite);
            foreach (SourceState state in states)
            {
                await fetcher.Bring(client, jobId, state, place, reporter, cancellation);
                if (state.IsMerged)
                {
                    await worker.Send(new KeepLine { Suite = suite, ProductId = state.ProductId, LineId = state.LineId, Commit = state.Commit }, cancellation);
                }
            }

            return [.. states.Select(state => new ProductSource { ProductId = state.ProductId, Name = state.Name, LineId = state.LineId, Commit = state.Commit })];
        }
    }
}
