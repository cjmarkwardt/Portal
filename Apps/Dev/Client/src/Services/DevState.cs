namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What the pages share: who is looking, and when what there is changes.
/// </summary>
internal interface IDevState
{
    /// <summary>Raised when who is looking changed, which alters what anything shows.</summary>
    event Action? Changed;

    /// <summary>Raised when the session was read again.</summary>
    event Action? SessionChanged;

    /// <summary>Gets how far changes are known, which what is loaded from now on is no older than.</summary>
    long Version { get; }

    /// <summary>Gets the session, once loaded.</summary>
    Session? Session { get; }

    /// <summary>Has a view told when what it shows changes, in place of what it followed before.</summary>
    /// <param name="view">The view.</param>
    /// <param name="watched">What it shows.</param>
    /// <param name="since">The <see cref="Version" /> from before that was loaded.</param>
    /// <param name="changed">Told when that changed.</param>
    void Follow(object view, Watched watched, long since, Action changed);

    /// <summary>Tells a view nothing more.</summary>
    /// <param name="view">The view.</param>
    void Unfollow(object view);

    /// <summary>Gets the session, loading it first, and starts watching for changes.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The session.</returns>
    /// <exception cref="DevError">The server did not answer.</exception>
    Task<Session> Load(CancellationToken cancellation = default);

    /// <summary>Reads the session again.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    Task Refresh(CancellationToken cancellation = default);

    /// <summary>
    /// Reads the session again after the portal's own login may have changed, raising <see cref="Changed" /> where
    /// another is looking now, so that what is shown is loaded as they may see it.
    /// </summary>
    /// <param name="cancellation">Ends the wait.</param>
    Task Recheck(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class DevState(IDevApi api) : IDevState, IDisposable
{
    private readonly TimeSpan pause = TimeSpan.FromSeconds(1);

    private readonly TimeSpan retry = TimeSpan.FromSeconds(5);

    private readonly TimeSpan settle = TimeSpan.FromMilliseconds(100);

    // No more than the server takes at once.
    private readonly int limit = 50;

    private readonly CancellationTokenSource stopped = new();

    private readonly Dictionary<object, (Watched Watched, Action Changed)> followers = new(ReferenceEqualityComparer.Instance);

    private Task<Session>? loading;

    private (List<Watched> Watched, CancellationTokenSource Cancel)? waiting;


    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public event Action? SessionChanged;

    /// <inheritdoc />
    public long Version { get; private set; }

    /// <inheritdoc />
    public Session? Session { get; private set; }

    /// <inheritdoc />
    public async Task<Session> Load(CancellationToken cancellation = default)
    {
        if (loading is null or { IsFaulted: true } or { IsCanceled: true })
        {
            loading = First(cancellation);
        }

        return Session ?? await loading;
    }

    /// <inheritdoc />
    public async Task Refresh(CancellationToken cancellation = default)
    {
        Session = await api.Send(new GetSession(), cancellation);
        SessionChanged?.Invoke();
    }

    /// <inheritdoc />
    public async Task Recheck(CancellationToken cancellation = default)
    {
        // Before the first load there is nothing that could be out of date.
        if (Session is null)
        {
            return;
        }

        string? before = Session.User?.Id;
        await Refresh(cancellation);
        if (Session.User?.Id != before)
        {
            Changed?.Invoke();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        stopped.Cancel();
        stopped.Dispose();
    }

    /// <inheritdoc />
    public void Follow(object view, Watched watched, long since, Action changed)
    {
        bool isSame = followers.TryGetValue(view, out (Watched Watched, Action Changed) known) && known.Watched == watched;
        followers[view] = (watched, changed);

        // What changed while it was loaded was not waited for on its behalf, so that is asked for too.
        if (!isSame)
        {
            bool isOlder = since > 0 && since < Version;
            Version = isOlder ? since : Version;
            if (waiting is { } current && (isOlder || !current.Watched.Contains(watched)))
            {
                current.Cancel.Cancel();
            }
        }
    }

    /// <inheritdoc />
    public void Unfollow(object view)
        => followers.Remove(view);

    private async Task<Session> First(CancellationToken cancellation = default)
    {
        // Known before anything is loaded, so that what changes meanwhile is not missed.
        Task<WaitResult> start = api.Send(new WaitChanges(), cancellation);
        await Refresh(cancellation);
        Version = (await start).Version;
        _ = Watch(stopped.Token);
        return Session!;
    }

    private List<Watched> Followed()
    {
        // The lower role taken on shows at the top of every page, whatever it is of.
        IEnumerable<Watched> own = Session?.Assumed is { } assumed ? [new() { SuiteId = assumed.SuiteId }] : [];
        return [.. followers.Values.Select(follower => follower.Watched).Concat(own).Distinct().Take(limit)];
    }

    private async Task Watch(CancellationToken cancellation = default)
    {
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                // A page sets up several views at once, which one request waits for.
                await Task.Delay(settle, cancellation);
                List<Watched> watched = Followed();
                if (watched.Count == 0)
                {
                    await Task.Delay(pause, cancellation);
                    continue;
                }

                long after = Version;

                WaitResult next;
                using (CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                {
                    waiting = (watched, cancel);
                    try
                    {
                        next = await api.Send(new WaitChanges { After = after, Watched = watched }, cancel.Token);
                    }
                    catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
                    {
                        // Asked again from the same version, so nothing is missed in between.
                        continue;
                    }
                    finally
                    {
                        waiting = null;
                    }
                }

                Version = Version < after ? Version : next.Version;
                if (next.Changed.Count > 0)
                {
                    HashSet<Watched> changed = [.. next.Changed.Where(index => index < watched.Count).Select(index => watched[index])];
                    await Refresh(cancellation);
                    foreach ((_, Action tell) in followers.Values.Where(follower => changed.Contains(follower.Watched)).ToList())
                    {
                        tell();
                    }

                    // Changes often come in bursts, which one reload answers.
                    await Task.Delay(pause, cancellation);
                }
            }
            catch (DevError)
            {
                await Task.Delay(retry, cancellation);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }
}
