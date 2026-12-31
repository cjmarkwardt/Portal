namespace Markwardt.Portal;

/// <summary>
/// One module while the portal runs: whether it is running, its settings, and what is under way in it.
/// </summary>
internal interface IModuleState
{
    /// <summary>Gets a value indicating whether the module is running.</summary>
    bool IsRunning { get; }

    /// <summary>Gets what is cancelled when the run under way, or the next one, ends.</summary>
    CancellationToken Stopping { get; }

    /// <summary>Gets or sets the settings an administrator filled in.</summary>
    IReadOnlyDictionary<string, string> Settings { get; set; }

    /// <summary>Starts a run.</summary>
    void Open();

    /// <summary>Lets a request into the running module.</summary>
    /// <param name="abort">Ends the request when the module is stopped and it does not end by itself.</param>
    /// <returns>What is disposed when the request is over, or <see langword="null" /> when the module is not running.</returns>
    IDisposable? Enter(Action abort);

    /// <summary>Tells what runs in the module to end, such as long requests.</summary>
    void Signal();

    /// <summary>Ends the run: no more requests get in, and those inside end or are aborted.</summary>
    /// <returns>Once none are left.</returns>
    Task Close();
}

/// <inheritdoc />
internal sealed class ModuleState : IModuleState
{
    private readonly TimeSpan patience = TimeSpan.FromSeconds(3);
    private readonly Lock guard = new();
    private readonly Dictionary<long, Action> inside = [];
    private CancellationTokenSource stopping = new();
    private TaskCompletionSource? drained;
    private long last;

    /// <inheritdoc />
    public bool IsRunning { get; private set; }

    /// <inheritdoc />
    public CancellationToken Stopping
    {
        get
        {
            lock (guard)
            {
                return stopping.Token;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> Settings { get; set; } = new Dictionary<string, string>();

    /// <inheritdoc />
    public void Open()
    {
        lock (guard)
        {
            // Not disposed: what ran before may still be holding its token.
            if (stopping.IsCancellationRequested)
            {
                stopping = new();
            }

            drained = null;
            IsRunning = true;
        }
    }

    /// <inheritdoc />
    public IDisposable? Enter(Action abort)
    {
        lock (guard)
        {
            if (!IsRunning)
            {
                return null;
            }

            long id = ++last;
            inside[id] = abort;
            return new Request(this, id);
        }
    }

    /// <inheritdoc />
    public void Signal()
    {
        CancellationTokenSource signalled;
        lock (guard)
        {
            signalled = stopping;
        }

        signalled.Cancel();
    }

    /// <inheritdoc />
    public async Task Close()
    {
        Task empty;
        lock (guard)
        {
            IsRunning = false;
            drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
            if (inside.Count == 0)
            {
                drained.TrySetResult();
            }

            empty = drained.Task;
        }

        Signal();
        await Task.WhenAny(empty, Task.Delay(patience));
        List<Action> left;
        lock (guard)
        {
            left = [.. inside.Values];
        }

        foreach (Action abort in left)
        {
            abort();
        }
    }

    private void Leave(long id)
    {
        lock (guard)
        {
            inside.Remove(id);
            if (inside.Count == 0)
            {
                drained?.TrySetResult();
            }
        }
    }

    private sealed class Request(ModuleState state, long id) : IDisposable
    {
        public void Dispose()
            => state.Leave(id);
    }
}
