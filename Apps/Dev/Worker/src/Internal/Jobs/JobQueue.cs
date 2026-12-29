namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Holds jobs, runs as many at once as set, and keeps them across restarts.
/// </summary>
internal interface IJobQueue
{
    /// <summary>Gets the jobs held, running or waiting.</summary>
    IReadOnlyList<string> Ids { get; }

    /// <summary>Takes a job, which runs when there is room. A job already held is left as it is.</summary>
    /// <param name="record">The job.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is kept.</returns>
    Task Add(JobRecord record, CancellationToken cancellation = default);

    /// <summary>Whether a job waits or runs that matches.</summary>
    /// <param name="matches">Which.</param>
    /// <returns>Whether so.</returns>
    bool Any(Func<JobRecord, bool> matches);

    /// <summary>Stops a job, which reports nothing more.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="cancellation">Cancels the wait for it to stop.</param>
    /// <returns>A task that completes once it has stopped.</returns>
    Task Cancel(string jobId, CancellationToken cancellation = default);

    /// <summary>Stops the jobs that match.</summary>
    /// <param name="matches">Says which.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>A task that completes once they have stopped.</returns>
    Task Cancel(Func<JobRecord, bool> matches, CancellationToken cancellation = default);

    /// <summary>Pauses AI work.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="hard">Whether to cut it off at once.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it was told.</returns>
    Task Pause(string jobId, bool hard, CancellationToken cancellation = default);

    /// <summary>Joins a prompt to AI work.</summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is joined.</returns>
    Task Send(SendToJob prompt, CancellationToken cancellation = default);

    /// <summary>Counts the jobs of a suite.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <returns>Those running and those waiting.</returns>
    (int Running, int Queued) Count(string suiteId);

    /// <summary>Takes up the jobs kept from before a restart.</summary>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are queued.</returns>
    Task Resume(CancellationToken cancellation = default);

    /// <summary>Stops everything for a shutdown, keeping the jobs for the next start.</summary>
    /// <returns>A task that completes once they have stopped.</returns>
    Task Shutdown();
}

/// <inheritdoc />
/// <param name="files">Keeps the jobs.</param>
/// <param name="events">Keeps events.</param>
/// <param name="settings">Says how many run at once.</param>
/// <param name="runner">Gives what carries a job out.</param>
/// <param name="logger">Records why a job broke.</param>
internal sealed class JobQueue(IDataFiles files, IEventLog events, ISettingsStore settings, Func<JobRecord, IJobRunner> runner, ILogger<JobQueue>? logger = null) : IJobQueue
{
    private readonly Lock gate = new();

    private readonly List<JobRecord> queued = [];

    private readonly Dictionary<string, (IJobContext Context, Task Done)> running = [];

    private readonly Dictionary<string, int> positions = [];

    private long order;

    private bool isStopping;

    /// <inheritdoc />
    public IReadOnlyList<string> Ids
    {
        get
        {
            lock (gate)
            {
                return [.. running.Keys, .. queued.Select(job => job.Id)];
            }
        }
    }

    /// <inheritdoc />
    public bool Any(Func<JobRecord, bool> matches)
    {
        lock (gate)
        {
            return queued.Any(matches) || running.Values.Any(active => matches(active.Context.Record));
        }
    }

    /// <inheritdoc />
    public async Task Add(JobRecord record, CancellationToken cancellation = default)
    {
        record.Id.AsId();

        lock (gate)
        {
            if (running.ContainsKey(record.Id) || queued.Any(job => job.Id == record.Id))
            {
                return;
            }

            record.Order = ++order;
        }

        await files.Write($"jobs/{record.Id}.json", record, cancellation);

        lock (gate)
        {
            queued.Add(record);
        }

        Pump();
    }

    /// <inheritdoc />
    public async Task Cancel(string jobId, CancellationToken cancellation = default)
    {
        Task? done = null;
        bool wasQueued;

        lock (gate)
        {
            wasQueued = queued.RemoveAll(job => job.Id == jobId) > 0;
            positions.Remove(jobId);

            if (running.TryGetValue(jobId, out (IJobContext Context, Task Done) active))
            {
                active.Context.Cancel();
                done = active.Done;
            }
        }

        if (wasQueued)
        {
            files.Delete($"jobs/{jobId}.json");
            Pump();
        }

        if (done is not null)
        {
            await done.WaitAsync(cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Cancel(Func<JobRecord, bool> matches, CancellationToken cancellation = default)
    {
        List<string> ids;

        lock (gate)
        {
            ids = [.. queued.Where(matches).Select(job => job.Id), .. running.Values.Where(active => matches(active.Context.Record)).Select(active => active.Context.Record.Id)];
        }

        foreach (string id in ids)
        {
            await Cancel(id, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Pause(string jobId, bool hard, CancellationToken cancellation = default)
    {
        IJobContext? context = null;
        bool wasQueued = false;

        lock (gate)
        {
            if (running.TryGetValue(jobId, out (IJobContext Context, Task Done) active))
            {
                context = active.Context;
            }
            else
            {
                wasQueued = queued.RemoveAll(job => job.Id == jobId && job.Work is not null) > 0;
                positions.Remove(jobId);
            }
        }

        if (wasQueued)
        {
            await events.Add(new WorkerEvent { Number = 0, JobId = jobId, Kind = WorkerEventKind.Paused });
            files.Delete($"jobs/{jobId}.json");
            Pump();
        }
        else if (context?.Record.Work is not null)
        {
            await context.Pause(hard, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Send(SendToJob prompt, CancellationToken cancellation = default)
    {
        IJobContext? context = null;
        JobRecord? waiting = null;

        lock (gate)
        {
            if (running.TryGetValue(prompt.JobId, out (IJobContext Context, Task Done) active))
            {
                context = active.Context;
            }
            else if (queued.FirstOrDefault(job => job.Id == prompt.JobId) is { Work: { } work } job)
            {
                job.Work = work with { Prompt = $"{work.Prompt}\n\n{prompt.Text}", Attachments = [.. work.Attachments, .. prompt.Attachments] };
                waiting = job;
            }
        }

        if (waiting is not null)
        {
            await files.Write($"jobs/{waiting.Id}.json", waiting, cancellation);
        }
        else if (context?.Record.Work is not null)
        {
            await context.Send(prompt, cancellation);
        }
        else
        {
            throw new WorkerException("The work has ended.");
        }
    }

    /// <inheritdoc />
    public (int Running, int Queued) Count(string suiteId)
    {
        lock (gate)
        {
            return (running.Values.Count(active => active.Context.Record.Suite.Id == suiteId), queued.Count(job => job.Suite.Id == suiteId));
        }
    }

    /// <inheritdoc />
    public async Task Resume(CancellationToken cancellation = default)
    {
        List<JobRecord> kept = [.. files.List("jobs").Select(files.Read<JobRecord>).OfType<JobRecord>().OrderBy(job => job.Order)];

        foreach (JobRecord job in kept)
        {
            // A script may already have published something, so it is not run a second time by itself.
            if (job.IsStarted && job.Work is null)
            {
                await events.Add(new WorkerEvent { Number = 0, JobId = job.Id, Kind = WorkerEventKind.Finished, Success = false, Text = "Dev's worker restarted while this ran. Start it again." });
                files.Delete($"jobs/{job.Id}.json");
                continue;
            }

            if (job is { IsStarted: true, IsPrompted: true, Work: { Kind: JobKind.Work } work })
            {
                job.Work = work with { Continue = true, Prompt = "Continue the work where it stopped.", Attachments = [] };
                await files.Write($"jobs/{job.Id}.json", job, cancellation);
            }

            lock (gate)
            {
                order = Math.Max(order, job.Order);
                queued.Add(job);
            }
        }

        Pump();
    }

    /// <inheritdoc />
    public async Task Shutdown()
    {
        List<(IJobContext Context, Task Done)> active;

        lock (gate)
        {
            isStopping = true;
            active = [.. running.Values];
        }

        foreach ((IJobContext context, _) in active)
        {
            context.Cancel();
        }

        await Task.WhenAny(Task.WhenAll(active.Select(item => item.Done)), Task.Delay(TimeSpan.FromSeconds(30)));
    }

    private void Pump()
    {
        List<WorkerEvent> waits = [];

        lock (gate)
        {
            if (isStopping)
            {
                return;
            }

            while (running.Count < Math.Max(1, settings.Current.MaxConcurrent))
            {
                JobRecord? next = queued.FirstOrDefault(job => !running.Values.Any(active => active.Context.Record.Key == job.Key || (job.IsLocalModel && active.Context.Record.IsLocalModel)));

                if (next is null)
                {
                    break;
                }

                queued.Remove(next);
                positions.Remove(next.Id);
                CancellationTokenSource stop = new();
                JobContext context = new(next, events, files, stop);
                TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
                running[next.Id] = (context, done.Task);
                _ = Task.Run(() => Execute(context, stop, done));
            }

            foreach ((JobRecord job, int index) in queued.Select((job, index) => (job, index)))
            {
                if (positions.GetValueOrDefault(job.Id) != index + 1)
                {
                    positions[job.Id] = index + 1;
                    waits.Add(new WorkerEvent { Number = 0, JobId = job.Id, Kind = WorkerEventKind.Queued, Position = index + 1 });
                }
            }

            foreach (WorkerEvent wait in waits)
            {
                _ = events.Add(wait);
            }
        }
    }

    private async Task Execute(IJobContext context, CancellationTokenSource stop, TaskCompletionSource done)
    {
        JobRecord job = context.Record;
        WorkerEvent? end = null;

        try
        {
            job.IsStarted = true;
            await files.Write($"jobs/{job.Id}.json", job, stop.Token);
            await context.Report(WorkerEventKind.Started);
            end = await runner(job).Run(context, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger?.LogWarning(exception, "The job {Job} failed.", job.Id);
            end = job.Work is null ? context.End(WorkerEventKind.Finished, exception.Message) : context.End(WorkerEventKind.Failed, exception.Message);
        }

        try
        {
            // A shutdown may kill the AI's program before it reaches the worker, which is not a failure of the work.
            if (end is { Kind: WorkerEventKind.Failed })
            {
                await Task.Delay(TimeSpan.FromSeconds(1), CancellationToken.None);
            }

            await context.Flush();

            bool keep;

            lock (gate)
            {
                keep = isStopping;
            }

            if (!keep)
            {
                if (end is not null && !context.IsCancelled)
                {
                    await events.Add(end);
                }

                files.Delete($"jobs/{job.Id}.json");
            }
        }
        finally
        {
            lock (gate)
            {
                running.Remove(job.Id);
            }

            stop.Dispose();
            done.TrySetResult();
            Pump();
        }
    }
}
