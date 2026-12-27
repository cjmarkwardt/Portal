namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What pages and their tabs share: loading what they show, again whenever it changes. What the user is typing lives
/// in fields that loading leaves alone.
/// </summary>
public abstract class LiveView : ComponentBase, IDisposable
{
    private Task? current;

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

    /// <summary>Gets who is looking.</summary>
    internal Session Session => State.Session!;

    /// <summary>Gets what identifies what is shown, so that another starts over.</summary>
    protected virtual string Key => string.Empty;

    /// <inheritdoc />
    public void Dispose()
    {
        disposed = true;
        State.Changed -= Refresh;
        Disposing();
        GC.SuppressFinalize(this);
    }

    /// <summary>Loads again and shows it.</summary>
    /// <returns>When it is loaded.</returns>
    public Task Reload()
    {
        if (current is { IsCompleted: false })
        {
            again = true;
            return current;
        }

        return current = Run();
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
        do
        {
            again = false;
            try
            {
                await State.Load();
                string at = Key;
                await Load();
                if (at == Key)
                {
                    Problem = null;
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
            }
        }
        while (again && !disposed);

        if (!disposed)
        {
            StateHasChanged();
        }
    }

    private void Refresh()
        => InvokeAsync(Reload);
}
