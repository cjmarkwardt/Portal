namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A job while it runs: what it reports, and what it is asked meanwhile.
/// </summary>
internal interface IJobContext : IEngineSink
{
    /// <summary>Gets the job.</summary>
    JobRecord Record { get; }

    /// <summary>Gets whether it was asked to pause, and how.</summary>
    PauseMode? Pausing { get; }

    /// <summary>Gets what is cancelled by a pause that comes before the AI has a conversation, so that what only prepares for it stops at once.</summary>
    CancellationToken Halted { get; }

    /// <summary>Gets whether it was cancelled, after which nothing is reported.</summary>
    bool IsCancelled { get; }

    /// <summary>Reports something of the job.</summary>
    /// <param name="kind">What.</param>
    /// <param name="text">What goes with it.</param>
    /// <param name="commit">A commit.</param>
    /// <returns>A task that completes once it is kept.</returns>
    Task Report(WorkerEventKind kind, string text = "", string? commit = null);

    /// <summary>Takes output of a script, which is reported in pieces.</summary>
    /// <param name="text">The output.</param>
    void Output(string text);

    /// <summary>Reports the output taken and not yet reported.</summary>
    /// <returns>A task that completes once it is kept.</returns>
    Task Flush();

    /// <summary>Makes a session the one that pauses and joined prompts go to.</summary>
    /// <param name="session">The session.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The prompts that were sent before there was a session.</returns>
    Task<IReadOnlyList<SendToJob>> Attach(IEngineSession session, CancellationToken cancellation = default);

    /// <summary>Joins a prompt to the job.</summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the AI has it or will get it.</returns>
    Task Send(SendToJob prompt, CancellationToken cancellation = default);

    /// <summary>Says that the AI's run is over, after which no prompt can join it.</summary>
    void Detach();

    /// <summary>Gives the work the images it asked for.</summary>
    /// <param name="requestId">The request.</param>
    /// <param name="answer">The images, or why there are none.</param>
    void Answer(string requestId, ImageAnswer answer);

    /// <summary>Asks the job to pause.</summary>
    /// <param name="hard">Whether to cut it off at once.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it was told.</returns>
    Task Pause(bool hard, CancellationToken cancellation = default);

    /// <summary>Stops the job, which reports nothing more.</summary>
    void Cancel();
}

/// <inheritdoc />
/// <param name="record">The job.</param>
/// <param name="events">Keeps events.</param>
/// <param name="files">Keeps the job.</param>
/// <param name="stop">Stops the job.</param>
internal sealed class JobContext(JobRecord record, IEventLog events, IDataFiles files, CancellationTokenSource stop) : IJobContext
{
    private readonly int outputLimit = 4 * 1024 * 1024;

    private readonly Lock gate = new();

    private readonly CancellationTokenSource halting = new();

    private readonly StringBuilder buffered = new();

    private readonly List<SendToJob> waiting = [];

    private readonly ConcurrentDictionary<string, TaskCompletionSource<ImageAnswer>> images = new();

    private IEngineSession? session;

    private bool isFlushing;

    private bool isDetached;

    private int written;

    /// <inheritdoc />
    public JobRecord Record => record;

    /// <inheritdoc />
    public PauseMode? Pausing { get; private set; }

    /// <inheritdoc />
    public bool IsCancelled { get; private set; }

    /// <inheritdoc />
    public CancellationToken Halted => halting.Token;

    /// <inheritdoc />
    public Task Report(WorkerEventKind kind, string text = "", string? commit = null)
        => IsCancelled ? Task.CompletedTask : events.Add(new WorkerEvent { Number = 0, JobId = record.Id, Kind = kind, Text = text, Commit = commit });

    /// <inheritdoc />
    public void Accepted()
    {
        lock (gate)
        {
            if (record.IsPrompted || IsCancelled)
            {
                return;
            }

            record.IsPrompted = true;
        }

        _ = files.Write($"jobs/{record.Id}.json", record);
    }

    /// <inheritdoc />
    public void Waiting(bool isWaiting)
        => _ = isWaiting ? Report(WorkerEventKind.Queued, "Waiting for the local model") : Report(WorkerEventKind.Started);

    /// <inheritdoc />
    public void Status(string text)
        => _ = Report(WorkerEventKind.Status, text);

    /// <inheritdoc />
    public void Usage(long tokens, IReadOnlyList<UsageWindow> windows)
    {
        if (!IsCancelled && (tokens > 0 || windows.Count > 0))
        {
            _ = events.Add(new WorkerEvent { Number = 0, JobId = record.Id, Kind = WorkerEventKind.Usage, Tokens = tokens, Windows = windows });
        }
    }

    /// <inheritdoc />
    public void Runs(string model)
    {
        if (!IsCancelled)
        {
            _ = events.Add(new WorkerEvent { Number = 0, JobId = record.Id, Kind = WorkerEventKind.Usage, Model = model });
        }
    }

    /// <inheritdoc />
    public void Helped(HelperUse use)
    {
        if (!IsCancelled)
        {
            _ = events.Add(new WorkerEvent { Number = 0, JobId = record.Id, Kind = WorkerEventKind.Usage, HelperUse = use });
        }
    }

    /// <inheritdoc />
    public void Handed(HelperTask task)
    {
        if (!IsCancelled)
        {
            _ = events.Add(new WorkerEvent { Number = 0, JobId = record.Id, Kind = WorkerEventKind.Helper, HelperTask = task });
        }
    }

    /// <inheritdoc />
    public async Task<ImageAnswer> Image(ImageRequest request, string folder, CancellationToken cancellation = default)
    {
        if (IsCancelled)
        {
            return new() { IsDone = true, Problem = "The work has ended." };
        }

        TaskCompletionSource<ImageAnswer> asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        images[request.Id] = asked;
        try
        {
            await events.Add(new WorkerEvent { Number = 0, JobId = record.Id, Kind = WorkerEventKind.Image, Image = request, ImageFolder = folder });
            using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancellation, stop.Token);
            return await asked.Task.WaitAsync(ending.Token);
        }
        finally
        {
            images.TryRemove(request.Id, out _);
        }
    }

    /// <inheritdoc />
    public void Answer(string requestId, ImageAnswer answer)
    {
        if (images.TryGetValue(requestId, out TaskCompletionSource<ImageAnswer>? asked))
        {
            asked.TrySetResult(answer);
        }
    }

    /// <inheritdoc />
    public void Output(string text)
    {
        lock (gate)
        {
            if (written > outputLimit || text.Length == 0)
            {
                return;
            }

            written += text.Length;
            buffered.Append(written > outputLimit ? "\n[More output is left out.]\n" : text);

            if (isFlushing)
            {
                return;
            }

            isFlushing = true;
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(300);
            await Flush();
        });
    }

    /// <inheritdoc />
    public Task Flush()
    {
        lock (gate)
        {
            isFlushing = false;

            if (buffered.Length == 0)
            {
                return Task.CompletedTask;
            }

            // Reported while the lock is held, so that pieces keep their order.
            string text = buffered.ToString();
            buffered.Clear();
            return Report(WorkerEventKind.Output, text);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SendToJob>> Attach(IEngineSession session, CancellationToken cancellation = default)
    {
        List<SendToJob> early;
        PauseMode? pause;

        lock (gate)
        {
            this.session = session;
            early = [.. waiting];
            waiting.Clear();
            pause = Pausing;
        }

        if (pause is not null)
        {
            await session.Pause(true, cancellation);
        }

        return early;
    }

    /// <inheritdoc />
    public async Task Send(SendToJob prompt, CancellationToken cancellation = default)
    {
        IEngineSession? current;

        lock (gate)
        {
            current = session;

            if (isDetached)
            {
                throw new WorkerException("The work has ended.");
            }

            if (current is null)
            {
                waiting.Add(prompt);
            }
        }

        if (current is not null)
        {
            await current.Send(prompt.Text, prompt.Attachments, cancellation);
        }
    }

    /// <inheritdoc />
    public void Detach()
    {
        lock (gate)
        {
            (isDetached, session) = (true, null);
        }
    }

    /// <inheritdoc />
    public async Task Pause(bool hard, CancellationToken cancellation = default)
    {
        IEngineSession? current;
        bool isBefore;

        lock (gate)
        {
            Pausing = hard || Pausing == PauseMode.Hard ? PauseMode.Hard : PauseMode.Soft;
            current = session;
            isBefore = current is null && !isDetached;
        }

        if (current is not null)
        {
            await current.Pause(hard, cancellation);
        }
        else if (isBefore)
        {
            await halting.CancelAsync();
        }
    }

    /// <inheritdoc />
    public void Cancel()
    {
        IsCancelled = true;
        stop.Cancel();
    }
}
