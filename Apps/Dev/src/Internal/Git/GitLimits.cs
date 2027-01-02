namespace Markwardt.Portal.Dev;

/// <summary>
/// What holds git back: an address that gave too many bad tokens is refused for a while, those without a token run
/// only so many at a time, in all and from one address, and nothing goes on that is taken too slowly.
/// </summary>
internal interface IGitLimits
{
    /// <summary>How long one without a token waits for its turn.</summary>
    TimeSpan Patience { get; set; }

    /// <summary>Whether an address has given too many bad tokens to be asked for another.</summary>
    /// <param name="address">The hash of the address.</param>
    /// <returns>Whether it has.</returns>
    bool IsBlocked(string address);

    /// <summary>Counts a bad token.</summary>
    /// <param name="address">The hash of the address.</param>
    void Fail(string address);

    /// <summary>Takes a turn for someone without a token, waiting for one.</summary>
    /// <param name="address">The hash of the address.</param>
    /// <param name="isContent">Whether it is for a large file, of which git fetches several at once.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The turn, to dispose once done, or null when none came free.</returns>
    Task<IDisposable?> Enter(string address, bool isContent, CancellationToken cancellation = default);

    /// <summary>Starts to watch how long one answer takes.</summary>
    /// <param name="cancellation">Ends with the request.</param>
    /// <returns>What it is sent with, to dispose once done.</returns>
    IGitPace Pace(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class GitLimits(TimeProvider time) : IGitLimits
{
    private readonly int badTokens = 20;
    private readonly TimeSpan window = TimeSpan.FromMinutes(15);
    private readonly int remembered = 10_000;
    private readonly int clones = 4;
    private readonly int clonesOfOne = 2;
    private readonly int files = 16;
    private readonly int filesOfOne = 8;
    private readonly int waiting = 64;

    private readonly Lock gate = new();
    private readonly Dictionary<string, List<DateTimeOffset>> failures = [];
    private readonly Dictionary<(string Address, bool IsContent), int> running = [];
    private TaskCompletionSource freed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int queued;

    /// <inheritdoc />
    public TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public bool IsBlocked(string address)
    {
        lock (gate)
        {
            return failures.TryGetValue(address, out List<DateTimeOffset>? times) && times.Count(at => time.GetUtcNow() - at < window) >= badTokens;
        }
    }

    /// <inheritdoc />
    public void Fail(string address)
    {
        lock (gate)
        {
            DateTimeOffset now = time.GetUtcNow();
            if (failures.Count >= remembered)
            {
                foreach (string old in failures.Where(item => now - item.Value[^1] >= window).Select(item => item.Key).ToList())
                {
                    failures.Remove(old);
                }

                // Whoever has this many addresses is not held back by any count of one.
                if (failures.Count >= remembered)
                {
                    failures.Clear();
                }
            }

            if (!failures.TryGetValue(address, out List<DateTimeOffset>? times))
            {
                failures[address] = times = [];
            }

            times.RemoveAll(at => now - at >= window);
            if (times.Count < badTokens)
            {
                times.Add(now);
            }
        }
    }

    /// <inheritdoc />
    public async Task<IDisposable?> Enter(string address, bool isContent, CancellationToken cancellation = default)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(Patience);
        bool isQueued = false;
        try
        {
            while (true)
            {
                Task next;
                lock (gate)
                {
                    (string, bool) key = (address, isContent);
                    int all = running.Where(item => item.Key.IsContent == isContent).Sum(item => item.Value);
                    if (all < (isContent ? files : clones) && running.GetValueOrDefault(key) < (isContent ? filesOfOne : clonesOfOne))
                    {
                        running[key] = running.GetValueOrDefault(key) + 1;
                        return new Turn(this, key);
                    }

                    if (!isQueued)
                    {
                        if (queued >= waiting)
                        {
                            return null;
                        }

                        queued++;
                        isQueued = true;
                    }

                    next = freed.Task;
                }

                await next.WaitAsync(limit.Token);
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            if (isQueued)
            {
                lock (gate)
                {
                    queued--;
                }
            }
        }
    }

    /// <inheritdoc />
    public IGitPace Pace(CancellationToken cancellation = default)
        => new GitPace(time, cancellation);

    private void Leave((string Address, bool IsContent) key)
    {
        lock (gate)
        {
            if (--running[key] == 0)
            {
                running.Remove(key);
            }

            freed.TrySetResult();
            freed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    private sealed class Turn(GitLimits limits, (string Address, bool IsContent) key) : IDisposable
    {
        private int left;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref left, 1) == 0)
            {
                limits.Leave(key);
            }
        }
    }
}
