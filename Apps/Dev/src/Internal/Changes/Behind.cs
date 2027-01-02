namespace Markwardt.Portal.Dev;

/// <summary>Keeps what each change lacks of its line, which only the worker can tell.</summary>
internal interface IBehind
{
    /// <summary>Has the changes of a suite counted again, once what is being done is saved; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="lineId">The only line to count, or null for all.</param>
    void Count(SuiteState suite, string? lineId = null);

    /// <summary>Counts the changes of every suite, trying again while the worker cannot say.</summary>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>A task.</returns>
    Task CountAll(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The worker.</param>
/// <param name="logger">Reports failures.</param>
internal sealed class Behind(IStore store, IWorkerClient worker, ILogger<Behind> logger) : IBehind
{
    private readonly int tries = 5;

    private readonly TimeSpan wait = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public void Count(SuiteState suite, string? lineId = null)
    {
        foreach (CountBehind request in Requests(suite, lineId))
        {
            string suiteId = suite.Id;
            store.Defer(cancellation => Count(suiteId, request, cancellation));
        }
    }

    /// <inheritdoc />
    public async Task CountAll(CancellationToken cancellation = default)
    {
        List<(string SuiteId, CountBehind Request)> left = await store.Run(() => store.Suites.SelectMany(suite => Requests(suite, null).Select(request => (suite.Id, request))).ToList(), cancellation);
        for (int attempt = 1; left.Count > 0; attempt++)
        {
            List<(string SuiteId, CountBehind Request)> failed = [];
            foreach ((string suiteId, CountBehind request) in left)
            {
                try
                {
                    await Count(suiteId, request, cancellation);
                }
                catch (Exception exception) when (!cancellation.IsCancellationRequested)
                {
                    logger.LogWarning(exception, "The changes of line {Line} could not be counted.", request.LineId);
                    failed.Add((suiteId, request));
                }
            }

            left = attempt < tries ? failed : [];
            if (left.Count > 0)
            {
                await Task.Delay(wait, cancellation);
            }
        }
    }

    // A merged change's line has moved on for good, so it is never behind.
    private IEnumerable<CountBehind> Requests(SuiteState suite, string? lineId)
        => suite.Changes.Peek()
            .Where(change => (change.WorkedOn || change.IsPinned) && change.LineId is not null && (lineId is null || change.LineId == lineId) && change.State is not (ChangeState.Merged or ChangeState.Released))
            .GroupBy(change => (change.ProductId, LineId: change.LineId!))
            .Select(line => new CountBehind { Suite = suite.Ref, ProductId = line.Key.ProductId, LineId = line.Key.LineId, ChangeIds = [.. line.Select(change => change.Id)] })
            .ToList();

    private async Task Count(string suiteId, CountBehind request, CancellationToken cancellation)
    {
        BehindCounts counts = await worker.Send(request, cancellation);
        await store.Run(
            () =>
            {
                foreach (string id in request.ChangeIds)
                {
                    if (store.Suite(suiteId)?.Changes.Find(id) is { } change)
                    {
                        change.Missing = [.. counts.Changes.GetValueOrDefault(id) ?? []];
                    }
                }
            },
            cancellation);
    }
}
