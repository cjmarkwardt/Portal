namespace Markwardt.Portal.Dev;

/// <summary>
/// Which runners are connected, and waking one that waits for something. Nothing of it is stored.
/// </summary>
internal interface IRunnerLink
{
    /// <summary>Whether a runner is waiting for work or was a moment ago.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <returns>Whether it is.</returns>
    bool IsOnline(string runnerId);

    /// <summary>When a runner was last there, which is no earlier than when this began to listen.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <returns>The time.</returns>
    DateTimeOffset LastHeard(string runnerId);

    /// <summary>Notes that a runner waits, until what is returned is disposed.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <returns>The end of the wait.</returns>
    IDisposable Polling(string runnerId);

    /// <summary>Notes that a runner was heard from.</summary>
    /// <param name="runnerId">The registration.</param>
    void Heard(string runnerId);

    /// <summary>Completes when something is queued for a runner after this is asked.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <returns>The wake.</returns>
    Task Signalled(string runnerId);

    /// <summary>Wakes a runner.</summary>
    /// <param name="runnerId">The registration.</param>
    void Signal(string runnerId);

    /// <summary>Queues something for a runner and wakes it once that is saved; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="control">What to hand out; its identifier and order are set here.</param>
    void Queue(ControlData control);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="time">The clock.</param>
internal sealed class RunnerLink(IStore store, TimeProvider time) : IRunnerLink
{
    // Long enough for a runner to come back between two waits and after a restart of its connection.
    private readonly TimeSpan lingering = TimeSpan.FromMinutes(2);

    private readonly Lock gate = new();

    private readonly DateTimeOffset started = time.GetUtcNow();

    private readonly Dictionary<string, Presence> runners = [];

    /// <inheritdoc />
    public bool IsOnline(string runnerId)
    {
        lock (gate)
        {
            return runners.TryGetValue(runnerId, out Presence? runner) && (runner.Waits > 0 || runner.Heard > time.GetUtcNow() - lingering);
        }
    }

    /// <inheritdoc />
    public DateTimeOffset LastHeard(string runnerId)
    {
        lock (gate)
        {
            return !runners.TryGetValue(runnerId, out Presence? runner) ? started
                : runner.Waits > 0 ? time.GetUtcNow()
                : runner.Heard > started ? runner.Heard : started;
        }
    }

    /// <inheritdoc />
    public IDisposable Polling(string runnerId)
    {
        lock (gate)
        {
            Presence runner = Of(runnerId);
            runner.Waits++;
            runner.Heard = time.GetUtcNow();
        }

        return new Wait(this, runnerId);
    }

    /// <inheritdoc />
    public void Heard(string runnerId)
    {
        lock (gate)
        {
            Of(runnerId).Heard = time.GetUtcNow();
        }
    }

    /// <inheritdoc />
    public Task Signalled(string runnerId)
    {
        lock (gate)
        {
            return Of(runnerId).Wake.Task;
        }
    }

    /// <inheritdoc />
    public void Signal(string runnerId)
    {
        TaskCompletionSource wake;
        lock (gate)
        {
            Presence runner = Of(runnerId);
            wake = runner.Wake;
            runner.Wake = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        wake.TrySetResult();
    }

    /// <inheritdoc />
    public void Queue(ControlData control)
    {
        control.Order = store.Global.NextOrder();
        store.Global.Controls.Add(control);
        store.Defer(_ =>
        {
            Signal(control.ComputerId);
            return Task.CompletedTask;
        });
    }

    private Presence Of(string runnerId)
    {
        if (!runners.TryGetValue(runnerId, out Presence? runner))
        {
            runners[runnerId] = runner = new();
        }

        return runner;
    }

    private void Left(string runnerId)
    {
        lock (gate)
        {
            Presence runner = Of(runnerId);
            runner.Waits--;
            runner.Heard = time.GetUtcNow();
        }
    }

    private sealed class Presence
    {
        public int Waits { get; set; }

        public DateTimeOffset Heard { get; set; }

        public TaskCompletionSource Wake { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Wait(RunnerLink link, string runnerId) : IDisposable
    {
        private int ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref ended, 1) == 0)
            {
                link.Left(runnerId);
            }
        }
    }
}
