namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// What happened to jobs, numbered in the order it happened and kept until the module has handled it.
/// </summary>
internal interface IEventLog
{
    /// <summary>Numbers and keeps an event.</summary>
    /// <param name="happened">The event, its number ignored.</param>
    /// <returns>A task that completes once it is on disk.</returns>
    Task Add(WorkerEvent happened);

    /// <summary>Gets the events after a number, waiting a while for one, and discards those up to it.</summary>
    /// <param name="after">The last event handled.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The events.</returns>
    Task<WorkerEvents> After(long after, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class EventLog : IEventLog
{
    private readonly string name = "events.json";

    private readonly TimeSpan patience = TimeSpan.FromSeconds(20);

    private readonly int most = 500;

    private readonly Lock gate = new();

    private readonly SemaphoreSlim writing = new(1, 1);

    private readonly IDataFiles files;

    private readonly List<WorkerEvent> events;

    private long last;

    private TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Reads what was kept.</summary>
    /// <param name="files">Keeps the events.</param>
    public EventLog(IDataFiles files)
    {
        this.files = files;
        EventFile? kept = files.Read<EventFile>(name);
        events = [.. kept?.Events ?? []];
        last = Math.Max(kept?.Last ?? 0, events.Count > 0 ? events[^1].Number : 0);
    }

    /// <inheritdoc />
    public Task Add(WorkerEvent happened)
    {
        TaskCompletionSource waiting;

        lock (gate)
        {
            events.Add(happened with { Number = ++last });
            waiting = arrived;
            arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        waiting.TrySetResult();
        return Save();
    }

    /// <inheritdoc />
    public async Task<WorkerEvents> After(long after, CancellationToken cancellation = default)
    {
        Task next;
        bool isPruned;

        lock (gate)
        {
            isPruned = events.RemoveAll(item => item.Number <= after) > 0;

            // A module that remembers more than the worker, whose data was lost, must still get what comes.
            last = Math.Max(last, after);
            next = arrived.Task;
        }

        if (isPruned)
        {
            await Save();
        }

        lock (gate)
        {
            if (events.Count > 0)
            {
                return new WorkerEvents { Events = [.. events.Take(most)] };
            }
        }

        try
        {
            await next.WaitAsync(patience, cancellation);
        }
        catch (TimeoutException)
        {
        }

        lock (gate)
        {
            return new WorkerEvents { Events = [.. events.Take(most)] };
        }
    }

    private async Task Save()
    {
        await writing.WaitAsync();

        try
        {
            EventFile content;

            lock (gate)
            {
                content = new EventFile { Last = last, Events = [.. events] };
            }

            await files.Write(name, content);
        }
        finally
        {
            writing.Release();
        }
    }
}
