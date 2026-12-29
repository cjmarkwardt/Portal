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
    private readonly IChangeMachine machine;
    private readonly IJobs jobs;
    private readonly IReleases releases;
    private readonly IActions actions;
    private readonly IEngineLimits limits;
    private readonly TimeProvider time;
    private readonly ILogger<EventProcessor> logger;
    private HashSet<string> suspects = [];

    /// <summary>Creates the processor.</summary>
    /// <param name="store">The state.</param>
    /// <param name="worker">The worker.</param>
    /// <param name="outbox">The requests to the worker.</param>
    /// <param name="machine">The change states.</param>
    /// <param name="jobs">The jobs.</param>
    /// <param name="releases">The releases.</param>
    /// <param name="actions">The runs.</param>
    /// <param name="limits">The engine limits.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">Reports failures.</param>
    public EventProcessor(IStore store, IWorkerClient worker, IOutbox outbox, IChangeMachine machine, IJobs jobs, IReleases releases, IActions actions, IEngineLimits limits, TimeProvider time, ILogger<EventProcessor> logger)
    {
        this.store = store;
        this.worker = worker;
        this.outbox = outbox;
        this.machine = machine;
        this.jobs = jobs;
        this.releases = releases;
        this.actions = actions;
        this.limits = limits;
        this.time = time;
        this.logger = logger;
        outbox.Rejected = (item, error, cancellation) => store.Run(() => Refused(item, error), cancellation);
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
                return store.Suites.SelectMany(suite => suite.Jobs.Where(job => job.ComputerId is null && job.IsSent).Select(job => job.Id)
                        .Concat(suite.Releases.Select(release => release.JobId).OfType<string>())
                        .Concat(suite.Runs.Where(run => run.IsRemote && run.State is RunState.Waiting or RunState.Running).Select(run => run.Id)))
                    .Where(id => !waiting.Contains(id))
                    .ToHashSet();
            },
            cancellation);
        WorkerStatus status = await worker.Send(new GetStatus(), cancellation);
        expected.ExceptWith(status.JobIds);
        suspects = expected;
    }

    private void Refused(OutboxData item, string error)
    {
        if (item.Joined is not { } prompt)
        {
            Handle(new() { Number = 0, JobId = item.JobId!, Kind = WorkerEventKind.Failed, Text = error });
        }
        else if (store.Suites.FirstOrDefault(suite => suite.Changes.Find(item.ChangeId) is not null) is { } suite)
        {
            machine.Return(suite, suite.Changes.Find(item.ChangeId)!, prompt);
        }
    }

    private bool Recover()
    {
        foreach (SuiteState suite in store.Suites)
        {
            foreach (JobData job in suite.Jobs.Where(job => suspects.Contains(job.Id)).ToList())
            {
                if (suite.Changes.Find(job.ChangeId) is not { } change)
                {
                    suite.Jobs.Remove(job.Id);
                    continue;
                }

                logger.LogWarning("The worker lost the job {Job}, which starts again.", job.Id);
                if (job.IsStarted && job.Kind == JobKind.Work && !job.Continue)
                {
                    // Whether the AI had the prompt went with the worker's job, so it is given again.
                    job.Continue = true;
                    job.Prompt = $"Continue the work where it stopped. It was asked:\n\n{job.Prompt}";
                }

                job.IsSent = false;
                outbox.Add(jobs.Request(suite, change, job), job.Id);
            }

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
            if (suite.Jobs.Find(item.JobId) is { } job)
            {
                Handle(suite, job, item);
            }
            else if (suite.Releases.FirstOrDefault(release => release.JobId == item.JobId) is { } release)
            {
                releases.Handle(suite, release, item);
            }
            else if (suite.Runs.Find(item.JobId) is { State: RunState.Waiting or RunState.Running } run)
            {
                actions.Handle(suite, run, item);
            }
        }
    }

    private void Handle(SuiteState suite, JobData job, WorkerEvent item)
    {
        ChangeData? change = suite.Changes.Find(job.ChangeId);
        bool isMain = change?.JobId == job.Id;
        switch (item.Kind)
        {
            case WorkerEventKind.Queued when isMain:
                job.Position = item.Position;
                job.Activity = item.Text.Length > 0 ? item.Text : "Waiting";
                break;
            case WorkerEventKind.Started when change is not null:
                job.IsStarted = true;
                job.Position = 0;
                job.Activity = "Working";

                break;
            case WorkerEventKind.Status when isMain:
                job.IsStarted = true;
                change!.HasCopy |= job.ComputerId is null;
                job.Activity = item.Text;
                change!.Thread.Add(new() { Id = Ids.New(), Kind = ThreadEntryKind.Status, Text = item.Text, Time = time.GetUtcNow(), EngineName = suite.Data.Engines.FirstOrDefault(engine => engine.Id == job.EngineId)?.Name });
                machine.Touch(change, null);
                break;
            case WorkerEventKind.Completed:
                change?.HasCopy |= job.ComputerId is null && job.Kind == JobKind.Work;
                machine.Completed(suite, job, item.Text, item.Commit, item.HasChanges);
                if (change is not null && job.Kind is JobKind.Work or JobKind.Merge or JobKind.Update)
                {
                    Refresh(suite, change);
                }

                break;
            case WorkerEventKind.Paused:
                change?.HasCopy |= job.ComputerId is null && job.Kind == JobKind.Work && job.IsStarted;
                job.IsStarted &= !item.IsUnprompted;
                machine.Paused(suite, job);
                break;
            case WorkerEventKind.Failed:
                change?.HasCopy |= job.ComputerId is null && job.Kind == JobKind.Work && job.IsStarted;
                job.IsStarted &= !item.IsUnprompted;
                if (item.IsRejection)
                {
                    machine.Rejected(suite, job, item.Text);
                }
                else
                {
                    machine.Failed(suite, job, item.Text);
                }

                break;
            case WorkerEventKind.LimitReached:
                job.IsStarted &= !item.IsUnprompted;
                machine.LimitReached(suite, job, item.ResetsAt);
                break;
            case WorkerEventKind.Usage when suite.Data.Engines.FirstOrDefault(engine => engine.Id == job.EngineId) is { } engine:
                limits.Record(engine, item.Tokens, item.Windows);
                if (limits.IsOver(engine))
                {
                    machine.PauseOverLimit(suite, engine);
                }

                break;
            default:
                break;
        }
    }

    // Which binary files a change altered, which cannot be merged with another's, only chosen between.
    private void Refresh(SuiteState suite, ChangeData change)
    {
        if (change.LineId is not { } lineId)
        {
            return;
        }

        DiffChange request = new() { Suite = suite.Ref, ProductId = change.ProductId, ChangeId = change.Id, LineId = lineId };
        string suiteId = suite.Id;
        store.Defer(async cancellation =>
        {
            ChangedFiles files = await worker.Send(request, cancellation);
            await store.Run(
                () =>
                {
                    if (store.Suite(suiteId)?.Changes.Find(request.ChangeId) is { } current)
                    {
                        current.BinaryPaths = [.. files.Files.Where(file => file.IsBinary).Select(file => file.Path)];
                    }
                },
                cancellation);
        });
    }
}
