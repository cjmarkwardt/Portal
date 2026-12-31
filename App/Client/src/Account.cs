namespace Markwardt.Portal.Client;

/// <summary>
/// Who is looking, shared by the menu, the pages and the dialogs.
/// </summary>
internal interface IAccount : IPortalViewer
{
    /// <summary>Gets who is looking, once known.</summary>
    MeView? Me { get; }

    /// <summary>Gets who is looking, asking the portal when not yet known.</summary>
    Task<MeView> Get(CancellationToken cancellation = default);

    /// <summary>
    /// Asks the portal again. Where the login has ended meanwhile, the page is loaded anew, so that nothing seen with
    /// it stays.
    /// </summary>
    new Task<MeView> Refresh(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Account : IAccount
{
    private readonly IPortalApi api;
    private readonly NavigationManager navigation;

    private Task<MeView>? asking;

    /// <summary>Follows the portal refusing what a login was needed for.</summary>
    /// <param name="api">The portal's API.</param>
    /// <param name="navigation">The address bar.</param>
    public Account(IPortalApi api, NavigationManager navigation)
    {
        this.api = api;
        this.navigation = navigation;
        api.Unauthorized += () => _ = Check();
    }

    /// <inheritdoc />
    public event Action? Changed;

    /// <inheritdoc />
    public MeView? Me { get; private set; }

    /// <inheritdoc />
    public async Task<MeView> Get(CancellationToken cancellation = default)
    {
        if (asking is null or { IsFaulted: true } or { IsCanceled: true })
        {
            asking = Refresh(cancellation);
        }

        return Me ?? await asking;
    }

    /// <inheritdoc />
    public async Task<MeView> Refresh(CancellationToken cancellation = default)
    {
        bool was = Me?.SignedIn == true;
        Me = await api.Get<MeView>("_portal/viewer", cancellation);
        if (was && !Me.SignedIn)
        {
            Leave();
        }
        else
        {
            Changed?.Invoke();
        }

        return Me;
    }

    /// <inheritdoc />
    async Task IPortalViewer.Refresh(CancellationToken cancellation)
        => await Refresh(cancellation);

    /// <inheritdoc />
    public async Task Logout(CancellationToken cancellation = default)
    {
        await api.Delete("_portal/session", cancellation);
        Leave();
    }

    // Loaded anew without the dialog, the page shows only what a visitor may see.
    private void Leave()
        => navigation.NavigateTo(navigation.DialogAddress(null), forceLoad: true, replace: true);

    private async Task Check()
    {
        try
        {
            if (Me?.SignedIn == true)
            {
                await Refresh();
            }
        }
        catch (ApiException)
        {
            // Asked again with the next refusal.
        }
    }
}
