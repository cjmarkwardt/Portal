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

    /// <summary>Gives running work the images it asked for.</summary>
    /// <param name="answer">The images.</param>
    void Answer(AnswerImage answer);

    /// <summary>Counts the jobs of a suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <returns>Those running and those waiting.</returns>
    (int Running, int Queued) Count(SuiteRef suite);

    /// <summary>Drops the jobs kept from before a restart, which nobody follows any more.</summary>
    void Discard();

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
/// <param name="runner">Gives what carries a job out.</param>
/// <param name="logger">Records why a job broke.</param>
/// <param name="gauge">The memory in use, when work waits for it.</param>
internal sealed class JobQueue(IDataFiles files, IEventLog events, Func<JobRecord, IJobRunner> runner, ILogger<JobQueue>? logger = null, IMemoryGauge? gauge = null) : IJobQueue
{
    // Kept free for each piece that just started and has not yet taken what it needs.
    private readonly long reserve = 1024L * 1024 * 1024;

    private readonly TimeSpan fresh = TimeSpan.FromSeconds(2);

    private readonly TimeSpan startsSettle = TimeSpan.FromMinutes(1);

    private readonly TimeSpan recheck = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, long> startedAt = [];

    private readonly Lock gate = new();

    private readonly List<JobRecord> queued = [];

    private readonly Dictionary<string, (IJobContext Context, Task Done)> running = [];

    private readonly Dictionary<string, int> positions = [];

    private long order;

    private MemoryUse? memory;

    private long readAt;

    private bool isReading;

    private bool isRechecking;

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
    public void Answer(AnswerImage answer)
    {
        lock (gate)
        {
            if (running.TryGetValue(answer.JobId, out (IJobContext Context, Task Done) active))
            {
                active.Context.Answer(answer.RequestId, new() { IsDone = true, Images = answer.Images, Problem = answer.Problem });
            }
        }
    }

    /// <inheritdoc />
    public (int Running, int Queued) Count(SuiteRef suite)
    {
        lock (gate)
        {
            return (running.Values.Count(active => active.Context.Record.Suite.IsSame(suite)), queued.Count(job => job.Suite.IsSame(suite)));
        }
    }

    /// <inheritdoc />
    public void Discard()
    {
        foreach (string file in files.List("jobs").ToList())
        {
            files.Delete(file);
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

            if (job is { IsStarted: true, Work: { } work })
            {
                job.Work = job.IsPrompted
                    ? work with { Prompt = "Continue the work where it stopped.", Attachments = [], KeepsUnsent = true }
                    : work with { KeepsUnsent = true };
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

    // What a job waits for besides memory.
    private string? Blocked(JobRecord job)
        => running.Values.Any(active => active.Context.Record.Key == job.Key) ? "Waiting for the change's other work"
            : null;

    // Whether there is memory for one more piece of work. One always runs, whatever it takes.
    private bool HasRoom()
    {
        if (gauge is null || running.Count == 0)
        {
            return true;
        }

        if (memory is null || Stopwatch.GetElapsedTime(readAt) > fresh)
        {
            Read();
            return false;
        }

        int starting = startedAt.Values.Count(started => Stopwatch.GetElapsedTime(started) < startsSettle);
        return memory.Used + (starting + 1) * reserve <= memory.Limit;
    }

    private void Read()
    {
        if (isReading)
        {
            return;
        }

        isReading = true;
        _ = Task.Run(async () =>
        {
            MemoryUse use = new(0, long.MaxValue);
            try
            {
                use = await gauge!.Read();
            }
            catch (Exception exception)
            {
                // Work is not held back for want of a measurement.
                logger?.LogWarning(exception, "The memory in use could not be measured.");
            }

            lock (gate)
            {
                memory = use;
                readAt = Stopwatch.GetTimestamp();
                isReading = false;
            }

            Pump();
        });
    }

    private void Recheck()
    {
        if (isRechecking)
        {
            return;
        }

        isRechecking = true;
        _ = Task.Delay(recheck).ContinueWith(
            _ =>
            {
                lock (gate)
                {
                    isRechecking = false;
                }

                Pump();
            },
            TaskScheduler.Default);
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

            bool isShort = false;
            while (true)
            {
                JobRecord? next = null;
                foreach (JobRecord job in queued.OrderBy(job => job.Priority).ThenBy(job => job.Order))
                {
                    if (Blocked(job) is not null)
                    {
                        continue;
                    }

                    if (!(isShort |= !HasRoom()))
                    {
                        next = job;
                        break;
                    }
                }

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
                startedAt[next.Id] = Stopwatch.GetTimestamp();
                _ = Task.Run(() => Execute(context, stop, done));
            }

            if (isShort && !isReading)
            {
                Recheck();
            }

            // While memory is being measured nothing is said, as what looks to wait may start at once.
            if (!isReading)
            {
                foreach ((JobRecord job, int index) in queued.OrderBy(job => job.Priority).ThenBy(job => job.Order).Select((job, index) => (job, index)))
                {
                    if (positions.GetValueOrDefault(job.Id) != index + 1)
                    {
                        positions[job.Id] = index + 1;
                        waits.Add(new WorkerEvent { Number = 0, JobId = job.Id, Kind = WorkerEventKind.Queued, Position = index + 1, Text = Blocked(job) ?? "Waiting for memory" });
                    }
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
                startedAt.Remove(job.Id);
            }

            stop.Dispose();
            done.TrySetResult();
            Pump();
        }
    }
}
