namespace Markwardt.Portal.Dev;

/// <summary>
/// Requests to the worker that are part of a change of state. They are saved with it and sent in order afterwards,
/// so a worker that is away gets them when it is back.
/// </summary>
internal interface IOutbox
{
    /// <summary>Queues a request; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="request">The request.</param>
    void Add<TResponse>(IRequest<TResponse> request);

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
/// <param name="maintenance">Says when nothing is to be written.</param>
/// <param name="logger">The log.</param>
internal sealed class Outbox(IStore store, IWorkerClient worker, IMaintenance maintenance, ILogger<Outbox> logger) : IOutbox
{
    private readonly TimeSpan patience = TimeSpan.FromMilliseconds(500);

    private readonly SemaphoreSlim sending = new(1, 1);

    /// <inheritdoc />
    public void Add<TResponse>(IRequest<TResponse> request)
    {
        store.Global.Outbox.Add(new()
        {
            Id = Ids.New(),
            Order = store.Global.NextOrder(),
            Type = request.GetType().Name,
            Json = JsonSerializer.Serialize(request, request.GetType(), DevJson.Options),
        });
        store.Defer(Deliver);
    }

    /// <inheritdoc />
    public async Task Deliver(CancellationToken cancellation = default)
        => await Task.WhenAny(Attempt(), Task.Delay(patience, cancellation));

    /// <inheritdoc />
    public async Task Flush(CancellationToken cancellation = default)
    {
        await sending.WaitAsync(cancellation);
        try
        {
            while (!maintenance.IsOn && await store.Run(Next, cancellation) is { } next)
            {
                try
                {
                    await Send(next, cancellation);
                }
                catch (DevException exception) when (exception.Status != 503)
                {
                    logger.LogWarning("The worker refused {Type}: {Message}", next.Type, exception.Message);
                }
                catch (DevException)
                {
                    break;
                }

                await store.Run(() => store.Global.Outbox.Remove(next.Id), cancellation);
            }
        }
        finally
        {
            sending.Release();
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

    // What is for a suite that cannot be reached waits, so that nothing is made anew where it was.
    private OutboxData? Next()
    {
        foreach (OutboxData item in store.Global.Outbox.Peek().OrderBy(item => item.Order))
        {
            if (JsonNode.Parse(item.Json) is not JsonObject request || request["suite"] is not JsonObject named || named["id"]?.GetValue<string>() is not { } suiteId
                || store.Global.Suites.Find(suiteId) is not { IsOld: false })
            {
                return item;
            }

            if (store.Suite(suiteId) is { } suite)
            {
                // Where the portal has the suite now, which may be elsewhere than when this was queued.
                named["location"] = suite.Location;
                return item with { Json = request.ToJsonString(DevJson.Options) };
            }
        }

        return null;
    }

    private Task Send(OutboxData item, CancellationToken cancellation = default)
        => item.Type switch
        {
            nameof(CancelJob) => Send<CancelJob, Done>(item, cancellation),
            nameof(RunProviderAction) => Send<RunProviderAction, ProviderState>(item, cancellation),
            nameof(AbortUpdate) => Send<AbortUpdate, Done>(item, cancellation),
            nameof(PinChange) => Send<PinChange, Done>(item, cancellation),
            nameof(DeleteCopy) => Send<DeleteCopy, Done>(item, cancellation),
            nameof(DeleteRepository) => Send<DeleteRepository, Done>(item, cancellation),
            nameof(DeleteSuiteData) => Send<DeleteSuiteData, Done>(item, cancellation),
            nameof(CancelImport) => Send<CancelImport, Done>(item, cancellation),
            nameof(Configure) => Send<Configure, Done>(item, cancellation),
            _ => Task.CompletedTask,
        };

    private Task Send<TRequest, TResponse>(OutboxData item, CancellationToken cancellation = default)
        where TRequest : IRequest<TResponse>
        => worker.Send(JsonSerializer.Deserialize<TRequest>(item.Json, DevJson.Options)!, cancellation);
}
