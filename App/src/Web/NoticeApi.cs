namespace Markwardt.Portal;

/// <summary>
/// Notices, the push switch of a browser, and what its pages have on screen, for the logged-in account.
/// </summary>
internal sealed class NoticeApi(INotices notices, INoticeStore store, IPushService push) : IEndpointGroup
{
    // More than a page shows, and small enough that a page cannot make the portal keep much.
    private readonly int mostThings = 100;

    private readonly int longestThing = 200;

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/_portal/notices", (Delegate)List);
        endpoints.MapPost("/_portal/notices/read", (Delegate)ReadAll);
        endpoints.MapPost("/_portal/notices/{id:long}/read", Read);
        endpoints.MapGet("/_portal/notices/preferences", (Delegate)Preferences);
        endpoints.MapPost("/_portal/notices/preferences", Choose);
        endpoints.MapGet("/_portal/notices/push", (Delegate)PushKey);
        endpoints.MapPost("/_portal/notices/push", Subscribe);
        endpoints.MapPost("/_portal/notices/push/state", State);
        endpoints.MapPost("/_portal/notices/push/off", Unsubscribe);
        endpoints.MapPost("/_portal/screen", Look);
    }

    private async Task<NoticesView> List(HttpContext context)
        => await notices.List(Id(context), context.RequestAborted);

    private async Task<IResult> ReadAll(HttpContext context)
    {
        await store.ReadAll(Id(context), context.RequestAborted);
        return Replies.Done();
    }

    private async Task<IResult> Read(HttpContext context, long id)
    {
        await store.Read(Id(context), id, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<NoticePreferencesView> Preferences(HttpContext context)
        => await notices.Preferences(Id(context), context.RequestAborted);

    private async Task<IResult> Choose(HttpContext context, NoticeChoiceRequest request)
    {
        await notices.Choose(Id(context), request, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<PushKeyView> PushKey(HttpContext context)
        => new() { Key = await push.PublicKey(context.RequestAborted) };

    private async Task<PushStateView> State(HttpContext context, PushRequest request)
        => new() { On = await push.IsOn(Session(context), request.Endpoint, context.RequestAborted) };

    private async Task<IResult> Subscribe(HttpContext context, PushRequest request)
    {
        await push.Subscribe(Id(context), Session(context), context.Request.Host.Host, request, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<IResult> Unsubscribe(HttpContext context, PushRequest request)
    {
        await push.Unsubscribe(Id(context), request.Endpoint, context.RequestAborted);
        return Replies.Done();
    }

    private async Task<IResult> Look(HttpContext context, ScreenRequest request)
    {
        if (request.Tab is not { Length: > 0 and <= 40 } tab || request.Things is not { } things || things.Count > mostThings || things.Any(thing => thing is not { Length: > 0 } || thing.Length > longestThing))
        {
            return Replies.Refused("That request is not understood.");
        }

        string module = context.Items[PortalSite.Module] is AppRecord app ? app.Id : NoticeKinds.Portal;
        await notices.Look(Id(context), tab, module, things, context.RequestAborted);
        return Replies.Done();
    }

    // Local administration reaches none of these, so there is always an account.
    private string Id(HttpContext context)
        => Viewer.Of(context)!.User!.Id;

    private string Session(HttpContext context)
        => Viewer.Of(context)!.Session!.Id;
}
