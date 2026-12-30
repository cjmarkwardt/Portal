namespace Markwardt.Portal.Dev;

/// <summary>Takes in what the worker reports, and finds out what it lost.</summary>
internal interface IEventProcessor
{
    /// <summary>Waits for one batch of events and handles it.</summary>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>A task.</returns>
    Task Pump(CancellationToken cancellation = default);

    /// <summary>Asks what the worker holds; what it lost is started again or failed after the next batch of events.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task.</returns>
    Task Reconcile(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class EventProcessor : IEventProcessor
{
    private readonly IStore store;
    private readonly IWorkerClient worker;
    private readonly IOutbox outbox;
    private readonly IReleases releases;
    private readonly IActions actions;
    private readonly ILogger<EventProcessor> logger;
    private HashSet<string> suspects = [];

    /// <summary>Creates the processor.</summary>
    /// <param name="store">The state.</param>
    /// <param name="worker">The worker.</param>
    /// <param name="outbox">The requests to the worker.</param>
    /// <param name="releases">The releases.</param>
    /// <param name="actions">The runs.</param>
    /// <param name="logger">Reports failures.</param>
    public EventProcessor(IStore store, IWorkerClient worker, IOutbox outbox, IReleases releases, IActions actions, ILogger<EventProcessor> logger)
    {
        this.store = store;
        this.worker = worker;
        this.outbox = outbox;
        this.releases = releases;
        this.actions = actions;
        this.logger = logger;
        outbox.Rejected = (item, error, cancellation) => store.Run(() => Handle(new() { Number = 0, JobId = item.JobId!, Kind = WorkerEventKind.Failed, Text = error }), cancellation);
    }

    /// <inheritdoc />
    public async Task Pump(CancellationToken cancellation = default)
    {
        await outbox.Deliver(cancellation);
        long after = await store.Run(() => store.Global.Meta.EventsAfter, cancellation);
        WorkerEvents events = await worker.Send(new GetEvents { After = after }, cancellation);
        foreach (WorkerEvent item in events.Events.OrderBy(item => item.Number))
        {
            try
            {
                await store.Run(
                    () =>
                    {
                        if (item.Number > store.Global.Meta.EventsAfter)
                        {
                            Handle(item);
                            store.Global.Meta.EventsAfter = item.Number;
                        }
                    },
                    cancellation);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One event that cannot be handled must not stop all that follow it.
                logger.LogError(exception, "The event {Number} of job {Job} could not be handled.", item.Number, item.JobId);
                await store.Run(() => store.Global.Meta.EventsAfter = item.Number, cancellation);
            }
        }

        if (suspects.Count > 0)
        {
            await store.Run(Recover, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Reconcile(CancellationToken cancellation = default)
    {
        await outbox.Flush(cancellation);
        HashSet<string> expected = await store.Run(
            () =>
            {
                HashSet<string> waiting = [.. store.Global.Outbox.Select(item => item.JobId).OfType<string>()];
                return store.Suites.SelectMany(suite => suite.Releases.Where(release => release.JobId is not null && release.Stage == ReleaseStage.Building).Select(release => release.JobId!)
                        .Concat(suite.Runs.Where(run => run.IsRemote && run.State is RunState.Waiting or RunState.Running).Select(run => run.Id)))
                    .Where(id => !waiting.Contains(id))
                    .ToHashSet();
            },
            cancellation);
        WorkerStatus status = await worker.Send(new GetStatus(), cancellation);
        expected.ExceptWith(status.JobIds);
        suspects = expected;
    }

    private bool Recover()
    {
        foreach (SuiteState suite in store.Suites)
        {
            foreach (ReleaseData release in suite.Releases.Where(release => release.JobId is not null && suspects.Contains(release.JobId)).ToList())
            {
                releases.Fail(suite, release, "The worker lost the build. Make the release again.");
            }

            foreach (RunData run in suite.Runs.Where(run => suspects.Contains(run.Id) && run.State is RunState.Waiting or RunState.Running).ToList())
            {
                actions.Finish(suite, run, false, "The worker lost the run.");
            }
        }

        suspects = [];
        return true;
    }

    private void Handle(WorkerEvent item)
    {
        foreach (SuiteState suite in store.Suites)
        {
            if (suite.Releases.FirstOrDefault(release => release.JobId == item.JobId && release.Stage == ReleaseStage.Building) is { } release)
            {
                releases.Handle(suite, release, item);
            }
            else if (suite.Runs.Find(item.JobId) is { State: RunState.Waiting or RunState.Running } run)
            {
                actions.Handle(suite, run, item);
            }
        }
    }
}
