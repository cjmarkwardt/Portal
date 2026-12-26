namespace Markwardt.Portal;

/// <summary>
/// Everything that arrives on an app's host: signing in there, deciding who gets through and handing the request to the app's module.
/// </summary>
internal interface IAppGateway
{
    /// <summary>Answers a request for an app.</summary>
    Task Handle(HttpContext context, AppRecord app);
}

/// <inheritdoc />
internal sealed class AppGateway(
    ISessionStore sessions,
    IUserStore users,
    IAccessService access,
    IAppStore apps,
    IAuthorizationCodes codes,
    IConnectionRegistry connections,
    IModuleHost modules,
    IPortalCookies cookies,
    PortalConfig config) : IAppGateway
{
    /// <inheritdoc />
    public async Task Handle(HttpContext context, AppRecord app)
    {
        CancellationToken cancellation = context.RequestAborted;
        if (context.Request.Path.StartsWithSegments(PortalProtocol.ReservedPath, out PathString rest))
        {
            if (rest == "/callback" && HttpMethods.IsGet(context.Request.Method))
            {
                await SignIn(context, app);
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
            }

            return;
        }

        Session? session = context.Request.Cookies[cookies.App] is { } secret ? await sessions.Find(secret, cancellation) : null;
        User? user = session is { Parent: not null } && session.AppId == app.Id ? await users.Find(session.UserId, cancellation) : null;
        bool isPublic = PublicPaths.Matches(app.Manifest.PublicPaths, context.Request.Path.Value ?? "/");

        if (IsForeign(context, config.Url(app.Subdomain)))
        {
            // Another site, which includes another app, may not act with the visitor's sign-in.
            if (!isPublic)
            {
                await Page.Message(context, StatusCodes.Status403Forbidden, "Refused", "This request came from another site.");
                return;
            }

            user = null;
        }

        Access? held = user is null ? null : await access.For(user.Id, cancellation);
        bool allowed = held?.CanOpen(app.Id) == true;
        if (!isPublic)
        {
            if (user is null)
            {
                Challenge(context, app);
                return;
            }

            if (!allowed)
            {
                await Page.Message(context, StatusCodes.Status403Forbidden, "No access", $"Your account has no access to {app.Manifest.Name}.", ($"{config.PortalUrl}/", "Your modules"));
                return;
            }
        }

        // Now and then a visit goes by way of the portal, so that using only apps keeps its cookie from running out.
        if (allowed && sessions.IsAging(session!) && IsNavigation(context.Request))
        {
            Challenge(context, app);
            return;
        }

        if (!app.IsEnabled)
        {
            await Page.Message(context, StatusCodes.Status503ServiceUnavailable, "Stopped", $"{app.Manifest.Name} is stopped.", ($"{config.PortalUrl}/", "Your modules"));
            return;
        }

        PortalIdentity identity = new()
        {
            PortalUrl = config.PortalUrl,
            AppUrl = config.Url(app.Subdomain),
            User = allowed ? held!.Describe(user!, app.Manifest) : null,
            Apps = allowed ? [.. (await apps.List(cancellation)).Where(other => held!.CanOpen(other.Id)).Select(other => new PortalAppLink { Name = other.Manifest.Name, Url = config.Url(other.Subdomain) })] : [],
        };

        using IDisposable? registration = allowed ? connections.Register(user!.Id, session!.RootId, context.Abort) : null;

        // Registered before the module can register anything, so that it runs after, and sees every cookie set.
        context.Response.OnStarting(() =>
        {
            Confine(context.Response);
            return Task.CompletedTask;
        });
        if (!await modules.Handle(app.Id, context, identity))
        {
            context.Response.Headers.RetryAfter = "5";
            await Page.Message(context, StatusCodes.Status503ServiceUnavailable, "One moment", $"{app.Manifest.Name} is not running.", refresh: 5);
        }
    }

    // A module's cookies are never the portal's, and never wider than the module's own host.
    private void Confine(HttpResponse response)
    {
        if (response.Headers.SetCookie.Count > 0)
        {
            response.Headers.SetCookie = response.Headers.SetCookie.Select(value => cookies.Confine(value!)).Where(value => value is not null).ToArray();
        }
    }

    private bool IsForeign(HttpContext context, string origin)
    {
        HttpRequest request = context.Request;
        bool safe = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method);
        bool upgrade = context.WebSockets.IsWebSocketRequest || request.Headers.Upgrade.Count > 0 || HttpMethods.IsConnect(request.Method);
        if (safe && !upgrade)
        {
            return false;
        }

        if (request.Headers.Origin.Count > 0)
        {
            return !string.Equals(request.Headers.Origin.ToString(), origin, StringComparison.OrdinalIgnoreCase);
        }

        return request.Headers["Sec-Fetch-Site"].ToString() is "cross-site" or "same-site";
    }

    // Only a whole page being opened can be sent elsewhere and back without the app noticing.
    private bool IsNavigation(HttpRequest request)
        => HttpMethods.IsGet(request.Method) && request.Headers["Sec-Fetch-Dest"] == "document";

    // Sends a browser to the portal to be recognized; anything else is told it is not signed in.
    private void Challenge(HttpContext context, AppRecord app)
    {
        HttpRequest request = context.Request;
        bool page = (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            && !context.WebSockets.IsWebSocketRequest
            && request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);
        if (!page)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        string state = Secrets.New();
        context.Response.Cookies.Append(cookies.State(state), "1", cookies.Options(TimeSpan.FromMinutes(10)));
        string back = $"{request.PathBase}{request.Path}{request.QueryString}";
        context.Response.Redirect($"{config.PortalUrl}/authorize?app={Uri.EscapeDataString(app.Id)}&state={state}&return={Uri.EscapeDataString(back)}");
    }

    private async Task SignIn(HttpContext context, AppRecord app)
    {
        AuthorizationCode? code = codes.Redeem(context.Request.Query["code"].ToString());
        string back = LocalPath.Of(context.Request.Query["return"].ToString());

        // The state cookie shows that this browser started the sign-in, so nobody can be signed in as someone else by a link.
        if (code is null || code.AppId != app.Id || context.Request.Cookies[cookies.State(code.State)] is null)
        {
            await Page.Message(context, StatusCodes.Status400BadRequest, "Sign-in expired", "Open the module again.", (back, "Try again"));
            return;
        }

        string secret = await sessions.CreateForApp(code.UserId, code.SessionId, app.Id, context.RequestAborted);
        context.Response.Cookies.Delete(cookies.State(code.State), cookies.Options());
        context.Response.Cookies.Append(cookies.App, secret, cookies.Options(sessions.CookieLifetime));
        context.Response.Redirect(back);
    }
}
