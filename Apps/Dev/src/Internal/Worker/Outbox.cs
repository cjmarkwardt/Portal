namespace Markwardt.Portal.Dev;

/// <summary>
/// Requests to the worker that are part of a change of state. They are saved with it and sent in order afterwards,
/// so a worker that is away gets them when it is back.
/// </summary>
internal interface IOutbox
{
    /// <summary>Told of a job the worker refused to start.</summary>
    Func<OutboxData, string, CancellationToken, Task>? Rejected { get; set; }

    /// <summary>Queues a request; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="request">The request.</param>
    /// <param name="jobId">The job it starts.</param>
    void Add<TResponse>(IRequest<TResponse> request, string? jobId = null);

    /// <summary>Takes back the request that starts a job, when not yet sent; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>Whether there was one.</returns>
    bool Withdraw(string jobId);

    /// <summary>Sends what waits, until done or the worker is away.</summary>
    /// <param name="cancellation">Cancels the sending.</param>
    /// <returns>A task.</returns>
    Task Flush(CancellationToken cancellation = default);

    /// <summary>Sends what waits, waiting only a moment for it: a worker that is slow to take it holds nobody up, and the sending goes on.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>A task.</returns>
    Task Deliver(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The worker.</param>
/// <param name="logger">The log.</param>
internal sealed class Outbox(IStore store, IWorkerClient worker, ILogger<Outbox> logger) : IOutbox
{
    private readonly TimeSpan patience = TimeSpan.FromMilliseconds(500);

    private readonly SemaphoreSlim sending = new(1, 1);
    private readonly HashSet<string> inFlight = [];

    /// <inheritdoc />
    public Func<OutboxData, string, CancellationToken, Task>? Rejected { get; set; }

    /// <inheritdoc />
    public void Add<TResponse>(IRequest<TResponse> request, string? jobId = null)
    {
        store.Global.Outbox.Add(new()
        {
            Id = Ids.New(),
            Order = store.Global.NextOrder(),
            Type = request.GetType().Name,
            Json = JsonSerializer.Serialize(request, request.GetType(), DevJson.Options),
            JobId = jobId,
        });
        store.Defer(Deliver);
    }

    /// <inheritdoc />
    public bool Withdraw(string jobId)
    {
        List<OutboxData> found = [.. store.Global.Outbox.Where(item => item.JobId == jobId)];

        if (found.Any(item => inFlight.Contains(item.Id)))
        {
            return false;
        }

        found.ForEach(item => store.Global.Outbox.Remove(item.Id));
        return found.Count > 0;
    }

    /// <inheritdoc />
    public async Task Deliver(CancellationToken cancellation = default)
        => await Task.WhenAny(Attempt(), Task.Delay(patience, cancellation));

    /// <inheritdoc />
    public async Task Flush(CancellationToken cancellation = default)
    {
        List<(OutboxData Item, string Error)> refused = [];
        await sending.WaitAsync(cancellation);
        try
        {
            while (await store.Run(Take, cancellation) is { } next)
            {
                string? error = null;
                bool isAway = false;
                try
                {
                    await Send(next, cancellation);
                }
                catch (DevException exception) when (exception.Status != 503)
                {
                    logger.LogWarning("The worker refused {Type}: {Message}", next.Type, exception.Message);
                    error = exception.Message;
                }
                catch (DevException)
                {
                    isAway = true;
                }

                await store.Run(
                    () =>
                    {
                        inFlight.Remove(next.Id);
                        if (!isAway)
                        {
                            store.Global.Outbox.Remove(next.Id);
                        }
                    },
                    cancellation);
                if (isAway)
                {
                    break;
                }

                if (error is not null && next.JobId is not null)
                {
                    refused.Add((next, error));
                }
            }
        }
        finally
        {
            sending.Release();
        }

        foreach ((OutboxData item, string error) in refused)
        {
            if (Rejected is { } rejected)
            {
                await rejected(item, error, cancellation);
            }
        }
    }

    private async Task Attempt()
    {
        try
        {
            await Flush(CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "What is queued for the worker could not be sent.");
        }
    }

    private OutboxData? Take()
    {
        OutboxData? next = store.Global.Outbox.OrderBy(item => item.Order).FirstOrDefault();

        if (next is not null)
        {
            inFlight.Add(next.Id);
        }

        return next;
    }

    private Task Send(OutboxData item, CancellationToken cancellation = default)
        => item.Type switch
        {
            nameof(CancelJob) => Send<CancelJob, Done>(item, cancellation),
            nameof(RunProviderAction) => Send<RunProviderAction, ProviderList>(item, cancellation),
            nameof(AbortUpdate) => Send<AbortUpdate, Done>(item, cancellation),
            nameof(PinChange) => Send<PinChange, Done>(item, cancellation),
            nameof(DeleteCopy) => Send<DeleteCopy, Done>(item, cancellation),
            nameof(DeleteRepository) => Send<DeleteRepository, Done>(item, cancellation),
            nameof(DeleteSuiteData) => Send<DeleteSuiteData, Done>(item, cancellation),
            nameof(CancelImport) => Send<CancelImport, Done>(item, cancellation),
            nameof(BuildRelease) => Send<BuildRelease, Done>(item, cancellation),
            nameof(RunScript) => Send<RunScript, Done>(item, cancellation),
            nameof(Configure) => Send<Configure, Done>(item, cancellation),
            _ => Task.CompletedTask,
        };

    private Task Send<TRequest, TResponse>(OutboxData item, CancellationToken cancellation = default)
        where TRequest : IRequest<TResponse>
        => worker.Send(JsonSerializer.Deserialize<TRequest>(item.Json, DevJson.Options)!, cancellation);
}
