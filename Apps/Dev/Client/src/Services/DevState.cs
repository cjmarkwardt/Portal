namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What the pages share: who is looking, and when what there is changes.
/// </summary>
internal interface IDevState
{
    /// <summary>Raised when something on the server changed, or who is looking.</summary>
    event Action? Changed;

    /// <summary>Raised when the session was read again.</summary>
    event Action? SessionChanged;

    /// <summary>Gets the session, once loaded.</summary>
    Session? Session { get; }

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

    private readonly CancellationTokenSource stopped = new();

    private Task<Session>? loading;

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public event Action? SessionChanged;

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

    private async Task<Session> First(CancellationToken cancellation = default)
    {
        await Refresh(cancellation);
        _ = Watch(stopped.Token);
        return Session!;
    }

    private async Task Watch(CancellationToken cancellation = default)
    {
        long version = 0;
        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                long next = (await api.Send(new WaitChanges { After = version }, cancellation)).Version;
                if (version != 0 && next != version)
                {
                    await Refresh(cancellation);
                    Changed?.Invoke();
                }

                version = next;

                // Changes often come in bursts, which one reload answers.
                await Task.Delay(pause, cancellation);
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
