namespace Markwardt.Portal.Dev;

/// <summary>
/// Requests to the worker that are part of a change of state. They are saved with it and sent in order afterwards,
/// so a worker that is away gets them when it is back.
/// </summary>
internal interface IOutbox
{
    /// <summary>Told of a job the worker refused to start, or a prompt it refused to take.</summary>
    Func<OutboxData, string, CancellationToken, Task>? Rejected { get; set; }

    /// <summary>Queues a request; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="request">The request.</param>
    /// <param name="jobId">The job it starts.</param>
    /// <param name="changeId">The change of a prompt sent to running work.</param>
    /// <param name="joined">That prompt.</param>
    void Add<TResponse>(IRequest<TResponse> request, string? jobId = null, string? changeId = null, PromptData? joined = null);

    /// <summary>Takes back the request that starts a job, when not yet sent; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="jobId">The job.</param>
    /// <returns>Whether there was one.</returns>
    bool Withdraw(string jobId);

    /// <summary>Sends what waits, until done or the worker is away.</summary>
    /// <param name="cancellation">Cancels the sending.</param>
    /// <returns>A task.</returns>
    Task Flush(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The worker.</param>
/// <param name="logger">The log.</param>
internal sealed class Outbox(IStore store, IWorkerClient worker, ILogger<Outbox> logger) : IOutbox
{
    private readonly SemaphoreSlim sending = new(1, 1);

    /// <inheritdoc />
    public Func<OutboxData, string, CancellationToken, Task>? Rejected { get; set; }

    /// <inheritdoc />
    public void Add<TResponse>(IRequest<TResponse> request, string? jobId = null, string? changeId = null, PromptData? joined = null)
    {
        store.Global.Outbox.Add(new()
        {
            Id = Ids.New(),
            Order = store.Global.NextOrder(),
            Type = request.GetType().Name,
            Json = JsonSerializer.Serialize(request, request.GetType(), DevJson.Options),
            JobId = jobId,
            ChangeId = changeId,
            Joined = joined,
        });
        store.Defer(Flush);
    }

    /// <inheritdoc />
    public bool Withdraw(string jobId)
    {
        List<OutboxData> found = [.. store.Global.Outbox.Where(item => item.JobId == jobId)];
        found.ForEach(item => store.Global.Outbox.Remove(item.Id));
        return found.Count > 0;
    }

    /// <inheritdoc />
    public async Task Flush(CancellationToken cancellation = default)
    {
        List<(OutboxData Item, string Error)> refused = [];
        await sending.WaitAsync(cancellation);
        try
        {
            while (await store.Run(() => store.Global.Outbox.OrderBy(item => item.Order).FirstOrDefault(), cancellation) is { } next)
            {
                string? error = null;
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
                    break;
                }

                await store.Run(
                    () =>
                    {
                        store.Global.Outbox.Remove(next.Id);
                        if (next.JobId is not null && error is null && store.Suites.Select(suite => suite.Jobs.Find(next.JobId)).FirstOrDefault(job => job is not null) is { } job)
                        {
                            job.IsSent = true;
                        }
                    },
                    cancellation);
                if (error is not null && (next.JobId is not null || next.Joined is not null))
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

    private Task Send(OutboxData item, CancellationToken cancellation = default)
        => item.Type switch
        {
            nameof(StartJob) => Send<StartJob, Done>(item, cancellation),
            nameof(SendToJob) => Send<SendToJob, Done>(item, cancellation),
            nameof(PauseJob) => Send<PauseJob, Done>(item, cancellation),
            nameof(CancelJob) => Send<CancelJob, Done>(item, cancellation),
            nameof(DeleteCopy) => Send<DeleteCopy, Done>(item, cancellation),
            nameof(DeleteRepository) => Send<DeleteRepository, Done>(item, cancellation),
            nameof(BuildRelease) => Send<BuildRelease, Done>(item, cancellation),
            nameof(RunScript) => Send<RunScript, Done>(item, cancellation),
            nameof(Configure) => Send<Configure, Done>(item, cancellation),
            _ => Task.CompletedTask,
        };

    private Task Send<TRequest, TResponse>(OutboxData item, CancellationToken cancellation = default)
        where TRequest : IRequest<TResponse>
        => worker.Send(JsonSerializer.Deserialize<TRequest>(item.Json, DevJson.Options)!, cancellation);
}
