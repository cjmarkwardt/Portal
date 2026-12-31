namespace Markwardt.Portal.Client;

/// <summary>
/// What the pages share: loading what they show and asking for changes.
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
    internal INotices Notices { get; set; } = default!;

    /// <summary>Gets the address bar.</summary>
    [Inject]
    internal NavigationManager Navigation { get; set; } = default!;

    /// <summary>Gets who is looking, as last asked: there once <see cref="Loaded" />.</summary>
    internal MeView Me => Account.Me!;

    /// <summary>Gets a value indicating whether a change is under way.</summary>
    protected bool Busy { get; private set; }

    /// <summary>Gets why the page could not be loaded.</summary>
    protected string? Problem { get; private set; }

    /// <summary>Gets a value indicating whether what the page shows is loaded.</summary>
    protected bool Loaded { get; private set; }

    /// <inheritdoc />
    protected override async Task OnParametersSetAsync()
        => await Reload();

    /// <summary>Loads what the page shows.</summary>
    protected virtual Task Load()
        => Task.CompletedTask;

    /// <summary>Loads the page again.</summary>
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

    /// <summary>
    /// Asks for a change, shows what came of it and loads the page again. Where the answer says where to go, it goes
    /// there; with <paramref name="leave" /> by loading that page anew, as after signing in or out.
    /// </summary>
    internal async Task<Reply?> Do(string path, object? body = null, bool leave = false)
    {
        if (Busy)
        {
            return null;
        }

        Busy = true;
        Notices.Show(null);
        try
        {
            Reply reply = await Api.Post(path, body);
            return await Finish(reply, leave);
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>Does what an answer says.</summary>
    internal async Task<Reply> Finish(Reply reply, bool leave)
    {
        if (reply.Url is { } url && !reply.IsError)
        {
            if (leave || url.Contains("://", StringComparison.Ordinal) || url.StartsWith("/authorize", StringComparison.Ordinal))
            {
                Navigation.NavigateTo(url, forceLoad: true);
                return reply;
            }

            Navigation.NavigateTo(url.TrimStart('/'));
            Notices.Show(reply);
            await Account.Refresh();
            return reply;
        }

        if (!leave || reply.IsError)
        {
            await Reload();
        }

        Notices.Show(reply);
        return reply;
    }
}
