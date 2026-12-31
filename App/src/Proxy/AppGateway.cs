namespace Markwardt.Portal;

/// <summary>
/// Everything that arrives on an app's host: signing in there, deciding who gets through and handing the request to the app's module.
/// An open module lets everyone through, as who they are when they are signed in, and checks the rest itself.
/// </summary>
internal interface IAppGateway
{
    /// <summary>Answers a request for a module, on the subdomain it came to: the module's own or one it had.</summary>
    Task Handle(HttpContext context, AppRecord app, string subdomain);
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
    IReservedApi reserved,
    IPortalCookies cookies,
    IMaintenance maintenance,
    PortalConfig config) : IAppGateway
{
    private readonly string recognition = "portal";

    private readonly string anonymous = "anonymous";

    private string Anonymous => cookies.Name("portal_anonymous");

    /// <inheritdoc />
    public async Task Handle(HttpContext context, AppRecord app, string subdomain)
    {
        CancellationToken cancellation = context.RequestAborted;

        // Every module is closed to all, admins too, so that nothing writes to its data.
        if (maintenance.IsClosed)
        {
            context.Response.Headers.CacheControl = "no-store";
            await Page.Message(context, StatusCodes.Status503ServiceUnavailable, "Maintenance", maintenance.Notice, ($"{config.PortalUrl}/", "Portal"));
            return;
        }

        if (context.Request.Path.StartsWithSegments(PortalProtocol.ReservedPath, out PathString rest))
        {
            if (rest == "/callback" && HttpMethods.IsGet(context.Request.Method))
            {
                await SignIn(context, app);
            }
            else if (rest == "/signin" && HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.Cookies.Delete(Anonymous, cookies.Options());
                Challenge(context, app, subdomain, LocalPath.Of(context.Request.Query["return"].ToString()));
            }
            else if (!await reserved.Handle(context, rest, await Caller(context, app, subdomain)))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
            }

            return;
        }

        (Session? session, User? user) = await Recognize(context, app);
        bool isPublic = app.Manifest.Open || PublicPaths.Matches(app.Manifest.PublicPaths, context.Request.Path.Value ?? "/");

        if (IsForeign(context, config.Url(subdomain)))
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
        bool allowed = held?.CanOpen(app.Manifest) == true;
        if (!isPublic)
        {
            if (user is null)
            {
                Challenge(context, app, subdomain, Here(context.Request));
                return;
            }

            if (!allowed)
            {
                await Page.Message(context, StatusCodes.Status403Forbidden, "No Access", $"Your account has no access to {app.Manifest.Name}.", ($"{config.PortalUrl}/", "Modules"));
                return;
            }
        }

        // Someone signed in to the portal is recognized on an open module without asking to be.
        if (app.Manifest.Open && user is null && IsPageLoad(context) && context.Request.Cookies[Anonymous] is null && context.Request.Query[recognition] != anonymous)
        {
            Challenge(context, app, subdomain, Here(context.Request), silent: true);
            return;
        }

        // Now and then a visit goes by way of the portal, so that using only apps keeps its cookie from running out.
        if (allowed && sessions.IsAging(session!) && IsNavigation(context.Request))
        {
            Challenge(context, app, subdomain, Here(context.Request));
            return;
        }

        if (!app.IsEnabled)
        {
            await Page.Message(context, StatusCodes.Status503ServiceUnavailable, "Disabled", $"{app.Manifest.Name} is disabled.", ($"{config.PortalUrl}/", "Modules"));
            return;
        }

        PortalIdentity identity = new()
        {
            PortalUrl = config.PortalUrl,
            AppUrl = config.Url(subdomain),
            User = allowed ? held!.Describe(user!, app.Manifest) : null,
            SessionId = allowed ? session!.RootId : null,
            Apps = allowed ? [.. (await apps.List(cancellation)).Where(other => other.IsEnabled && held!.CanOpen(other.Manifest)).Select(other => new PortalAppLink { Name = other.Manifest.Name, Url = config.Url(other.Subdomain) })] : [],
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
            await Page.Message(context, StatusCodes.Status503ServiceUnavailable, "One Moment", $"{app.Manifest.Name} is not running.", refresh: 5);
        }
    }

    // Who the module's own cookie says this is.
    private async Task<(Session? Session, User? User)> Recognize(HttpContext context, AppRecord app)
    {
        CancellationToken cancellation = context.RequestAborted;
        Session? session = context.Request.Cookies[cookies.App] is { } secret ? await sessions.Find(secret, cancellation) : null;
        User? user = session is { Parent: not null } && session.AppId == app.Id ? await users.Find(session.UserId, cancellation) : null;
        return (session, user is { IsActive: true } ? user : null);
    }

    private async Task<PortalCaller> Caller(HttpContext context, AppRecord app, string subdomain)
    {
        User? user = (await Recognize(context, app)).User;
        return new PortalCaller
        {
            User = user,
            Access = user is null ? new Access() : await access.For(user.Id, context.RequestAborted),
            Origin = config.Url(subdomain),
            OnModule = true,
        };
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

    private bool IsPageLoad(HttpContext context)
        => HttpMethods.IsGet(context.Request.Method)
            && !context.WebSockets.IsWebSocketRequest
            && context.Request.Headers.Upgrade.Count == 0
            && context.Request.Headers["Sec-Fetch-Dest"].ToString() is "" or "document"
            && context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

    private string Here(HttpRequest request)
        => $"{request.PathBase}{request.Path}{request.QueryString}";

    // Sends a browser to the portal to be recognized; anything else is told it is not signed in.
    // Silently, one that the portal does not know comes back as it was rather than being asked to sign in.
    private void Challenge(HttpContext context, AppRecord app, string subdomain, string back, bool silent = false)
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
        context.Response.Redirect($"{config.PortalUrl}/authorize?app={Uri.EscapeDataString(app.Id)}&host={subdomain}&state={state}&return={Uri.EscapeDataString(back)}{(silent ? "&silent=1" : string.Empty)}");
    }

    private async Task SignIn(HttpContext context, AppRecord app)
    {
        string back = LocalPath.Of(context.Request.Query["return"].ToString());
        if (context.Request.Query["anonymous"] == "1")
        {
            Stay(context, context.Request.Query["state"].ToString(), back);
            return;
        }

        AuthorizationCode? code = codes.Redeem(context.Request.Query["code"].ToString());

        // The state cookie shows that this browser started the sign-in, so nobody can be signed in as someone else by a link.
        if (code is null || code.AppId != app.Id || context.Request.Cookies[cookies.State(code.State)] is null)
        {
            await Page.Message(context, StatusCodes.Status400BadRequest, "Sign-In Expired", "Open the module again.", (back, "Try Again"));
            return;
        }

        string secret = await sessions.CreateForApp(code.UserId, code.SessionId, app.Id, context.RequestAborted);
        context.Response.Cookies.Delete(cookies.State(code.State), cookies.Options());
        context.Response.Cookies.Delete(Anonymous, cookies.Options());
        context.Response.Cookies.Append(cookies.App, secret, cookies.Options(sessions.CookieLifetime));
        context.Response.Redirect(back);
    }

    // The portal does not know this browser: it goes on as a visitor, and is not asked again for a little while.
    private void Stay(HttpContext context, string state, string back)
    {
        if (context.Request.Cookies[cookies.State(state)] is null)
        {
            // A browser that keeps no cookies would go round for ever, so the address says it was asked.
            context.Response.Redirect($"{back}{(back.Contains('?') ? '&' : '?')}{recognition}={anonymous}");
            return;
        }

        context.Response.Cookies.Delete(cookies.State(state), cookies.Options());
        context.Response.Cookies.Append(Anonymous, "1", cookies.Options(TimeSpan.FromMinutes(1)));
        context.Response.Redirect(back);
    }
}
