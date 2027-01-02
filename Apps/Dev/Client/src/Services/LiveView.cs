namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What pages and their tabs share: loading what they show, again whenever it changes. What the user is typing lives
/// in fields that loading leaves alone.
/// </summary>
public abstract class LiveView : ComponentBase, IDisposable
{
    private TaskCompletionSource next = new();

    private bool isLoading;

    private bool again;

    private bool disposed;

    private string? shown;

    /// <summary>Gets the server.</summary>
    [Inject]
    internal IDevApi Api { get; set; } = default!;

    /// <summary>Gets the shared state.</summary>
    [Inject]
    internal IDevState State { get; set; } = default!;

    /// <summary>Gets the address bar.</summary>
    [Inject]
    internal NavigationManager Navigation { get; set; } = default!;

    /// <summary>Gets a value indicating whether what is shown is loaded.</summary>
    protected bool Loaded { get; private set; }

    /// <summary>Gets why it could not be loaded.</summary>
    protected string? Problem { get; private set; }

    /// <summary>Gets how the server refused what is shown, when it did.</summary>
    protected HttpStatusCode? Refusal { get; private set; }

    /// <summary>Gets who is looking.</summary>
    internal Session Session => State.Session!;

    /// <summary>Gets what identifies what is shown, so that another starts over.</summary>
    protected virtual string Key => string.Empty;

    /// <summary>Gets what is shown, so that it is loaded again when that changes, or null where it is not.</summary>
    protected virtual Watched? Watching { get; } = new();

    /// <inheritdoc />
    public void Dispose()
    {
        disposed = true;
        State.Changed -= Refresh;
        State.Unfollow(this);
        Disposing();
        GC.SuppressFinalize(this);
    }

    /// <summary>Loads again and shows it.</summary>
    /// <returns>When a loading that began after this call is shown, not waiting for those that later changes ask for.</returns>
    public Task Reload()
    {
        Task shownThen = next.Task;
        again = true;
        if (!isLoading)
        {
            // What goes wrong is carried by the task returned.
            _ = Run();
        }

        return shownThen;
    }

    /// <inheritdoc />
    protected override void OnInitialized()
        => State.Changed += Refresh;

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
    {
        if (shown != Key)
        {
            shown = Key;
            Loaded = false;
            Reset();
        }

        await Reload();
    }

    /// <summary>Loads what is shown.</summary>
    /// <returns>When it is loaded.</returns>
    protected abstract Task Load();

    /// <summary>Forgets what belongs to what was shown before.</summary>
    protected virtual void Reset()
    {
    }

    /// <summary>Lets go of what the view holds.</summary>
    protected virtual void Disposing()
    {
    }

    /// <summary>Has a request carried out and loads again.</summary>
    /// <typeparam name="TResponse">The answer.</typeparam>
    /// <param name="request">The request.</param>
    /// <returns>The answer.</returns>
    internal async Task<TResponse> Do<TResponse>(IRequest<TResponse> request)
    {
        TResponse response = await Api.Send(request);
        await Reload();
        return response;
    }

    private async Task Run()
    {
        isLoading = true;
        while (again && !disposed)
        {
            again = false;
            TaskCompletionSource loading = next;
            next = new();
            long? since = null;
            try
            {
                await State.Load();
                since = State.Version;
                string at = Key;
                await Load();
                if (at == Key)
                {
                    Problem = null;
                    Refusal = null;
                    Loaded = true;
                }
                else
                {
                    again = true;
                }
            }
            catch (DevError error)
            {
                Problem = error.Message;

                // What is refused is no longer shown, such as to someone banned while looking.
                if (error.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
                {
                    Loaded = false;
                    Refusal = error.Status;
                }
            }
            catch (Exception exception)
            {
                isLoading = false;
                loading.TrySetException(exception);
                throw;
            }

            if (!disposed && since is { } known)
            {
                Follow(known);
            }

            // Shown after each loading: changes can keep arriving faster than they are loaded, such as while the AI works.
            if (!disposed)
            {
                StateHasChanged();
            }

            loading.TrySetResult();
        }

        isLoading = false;
        next.TrySetResult();
    }

    private void Follow(long since)
    {
        if (Watching is { } watched)
        {
            State.Follow(this, watched, since, Refresh);
        }
        else
        {
            State.Unfollow(this);
        }
    }

    private void Refresh()
        => InvokeAsync(Reload);
}
