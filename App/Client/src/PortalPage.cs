namespace Markwardt.Portal.Client;

/// <summary>
/// What the pages and dialogs share: loading what they show and asking for changes.
/// </summary>
public abstract class PortalPage : ComponentBase
{
    /// <summary>Gets the API.</summary>
    [Inject]
    internal IPortalApi Api { get; set; } = default!;

    /// <summary>Gets who is looking.</summary>
    [Inject]
    internal IAccount Account { get; set; } = default!;

    /// <summary>Gets where outcomes are shown.</summary>
    [Inject]
    internal IFlash Flash { get; set; } = default!;

    /// <summary>Gets the address bar.</summary>
    [Inject]
    internal NavigationManager Navigation { get; set; } = default!;

    /// <summary>Gets who is looking, as last asked: there once <see cref="Loaded" />.</summary>
    internal MeView Me => Account.Me!;

    /// <summary>Gets a value indicating whether a change is under way.</summary>
    protected bool Busy { get; private set; }

    /// <summary>Gets why what is shown could not be loaded.</summary>
    protected string? Problem { get; private set; }

    /// <summary>Gets a value indicating whether what is shown is loaded.</summary>
    protected bool Loaded { get; private set; }

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
        => await Reload();

    /// <summary>Loads what is shown.</summary>
    protected virtual Task Load()
        => Task.CompletedTask;

    /// <summary>Loads it again.</summary>
    protected async Task Reload()
    {
        try
        {
            await Account.Get();
            await Load();
            Problem = null;
            Loaded = true;
        }
        catch (ApiException exception)
        {
            Problem = exception.Message;
        }
    }

    /// <summary>Asks for a change, shows what came of it and loads again, or goes where the answer says.</summary>
    internal async Task<Reply?> Do(string path, object? body = null)
    {
        if (Busy)
        {
            return null;
        }

        Busy = true;
        Flash.Show(null);
        try
        {
            return await Finish(await Api.Post(path, body));
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>Does what an answer says.</summary>
    internal async Task<Reply> Finish(Reply reply)
    {
        if (reply.Url is { } url && !reply.IsError)
        {
            Navigation.NavigateTo(url, forceLoad: true);
            return reply;
        }

        await Reload();

        // What asks for a code says so where the code is typed.
        Flash.Show(reply.NeedsCode ? null : reply);
        return reply;
    }

    /// <summary>Loads the page anew without a dialog, once the login is gone.</summary>
    internal void Leave()
        => Navigation.NavigateTo(Navigation.DialogAddress(null), forceLoad: true, replace: true);
}
