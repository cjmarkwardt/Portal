namespace Markwardt.Portal;

/// <summary>
/// What every request goes through: which address it came to, who it is, what they may open, and that a change was
/// really asked for by them. A request on the local port is an administrator without logging in.
/// </summary>
internal interface IPortalSite
{
    /// <summary>Handles a request.</summary>
    /// <param name="context">The request.</param>
    /// <param name="next">What answers a request that may go on.</param>
    /// <returns>Once handled.</returns>
    Task Invoke(HttpContext context, RequestDelegate next);
}

/// <inheritdoc />
internal sealed class PortalSite(
    ISessionStore sessions,
    IUserStore users,
    IAccessService access,
    IAccountService accounts,
    IAvatarStore avatars,
    IPortalCookies cookies,
    IClientFiles files,
    IMaintenance maintenance,
    IAppStore apps,
    IAppManager manager,
    IModuleCatalog catalog,
    IModuleStates states,
    IModuleLogs logs,
    IConnectionRegistry connections,
    PortalConfig config,
    ILogger<PortalSite> logger) : IPortalSite
{
    private readonly string reserved = PortalProtocol.ReservedPath;

    private readonly string[] openApis = ["viewer", "boot", "me", "people", "session", "session/passkey", "passkey/options", "forgot", "forgot/code", "password", "signup", "signup/code", "invite", "pages/privacy", "pages/terms"];

    // What stays while the portal is in maintenance: logging in and out, and what says so.
    private readonly string[] maintenanceApis = ["viewer", "boot", "me", "session", "session/passkey", "passkey/options", "pages/privacy", "pages/terms"];

    private readonly string[] localNames = ["localhost", "127.0.0.1", "[::1]"];

    private readonly string[] localApis = ["viewer", "boot", "me", "people", "avatar", "admin"];

    private readonly string[] forwarding = ["Forwarded", "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Real-IP"];

    private readonly Lazy<string> policy = new(() =>
    {
        string runners = string.Concat(catalog.Modules.SelectMany(module => module.Manifest.LoopbackPorts).Distinct().Select(port => $" http://127.0.0.1:{port}"));
        return $"default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; media-src 'self' blob:; connect-src 'self'{runners}; object-src 'none'; base-uri 'self'; frame-ancestors 'none'";
    });

    /// <summary>Gets the header the web app puts on every change, which no other site can without being allowed to.</summary>
    public static string ApiHeader { get; } = "X-Portal";

    /// <summary>Gets what a request on a module's address is marked with, the module being the value.</summary>
    public static object Module { get; } = new();

    /// <inheritdoc />
    public async Task Invoke(HttpContext context, RequestDelegate next)
    {
        bool local = context.Connection.LocalPort == config.LocalPort;
        HttpRequest request = context.Request;
        Secure(context, local);
        if (local)
        {
            if (await AdmitLocal(context))
            {
                await Pass(context, next);
            }

            return;
        }

        string host = request.Host.Host.TrimEnd('.').ToLowerInvariant();
        AppRecord? app = null;
        string subdomain = string.Empty;
        if (host != config.PortalHost)
        {
            if (host == config.Domain.ToLowerInvariant())
            {
                context.Response.StatusCode = StatusCodes.Status308PermanentRedirect;
                context.Response.Headers.Location = $"{config.PortalUrl}{request.PathBase.ToUriComponent()}{request.Path.ToUriComponent()}{request.QueryString}";
                return;
            }

            if (host.EndsWith($".{config.Domain}", StringComparison.OrdinalIgnoreCase))
            {
                // While the portal is still starting the modules, requests for them wait, as they do while it is restarting.
                await manager.Ready.WaitAsync(context.RequestAborted);
                subdomain = host[..^(config.Domain.Length + 1)];
                app = await apps.FindBySubdomain(subdomain, context.RequestAborted);
            }

            if (app is null)
            {
                await Page.Message(context, StatusCodes.Status404NotFound, "Nothing Here", "There is nothing at this address.", ($"{config.PortalUrl}/", "Home"));
                return;
            }

            context.Items[Module] = app;
        }

        // The web app's own files hold nothing that is anyone's.
        if (IsFile(request))
        {
            await next(context);
            return;
        }

        await Recognize(context);
        if (request.Path.StartsWithSegments(reserved, out PathString rest))
        {
            if (await AdmitApi(context, rest))
            {
                await Pass(context, next);
            }
        }
        else if (app is null)
        {
            if (await AdmitPage(context))
            {
                await Pass(context, next);
            }
        }
        else
        {
            await Hand(context, next, app, subdomain);
        }
    }

    private void Secure(HttpContext context, bool local)
    {
        IHeaderDictionary headers = context.Response.Headers;
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        if (config.IsSecure && !local)
        {
            headers.StrictTransportSecurity = "max-age=31536000";
        }

        // One policy for everything served, unless what answers sets a stricter one of its own.
        context.Response.OnStarting(() =>
        {
            if (context.Response.Headers.ContentSecurityPolicy.Count == 0)
            {
                context.Response.Headers.ContentSecurityPolicy = policy.Value;
            }

            return Task.CompletedTask;
        });
    }

    private bool IsFile(HttpRequest request)
        => (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            && !request.Path.StartsWithSegments(reserved)
            && request.Path.Value is { Length: > 1 } path
            && files.GetFileInfo(path).Exists;

    // Goes on with a request for the portal itself.
    private async Task Pass(HttpContext context, RequestDelegate next)
    {
        context.Response.Headers.CacheControl = "no-cache, no-store";

        // What the portal is sent is small, and much of it can be sent by anyone.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = context.Request.Path == $"{reserved}/account/avatar" ? avatars.MaximumBytes : 64 * 1024;
        }

        try
        {
            await next(context);
        }
        catch (PortalException exception) when (!context.Response.HasStarted)
        {
            if (context.Request.Path.StartsWithSegments(reserved))
            {
                await Replies.Refused(exception.Message).ExecuteAsync(context);
                return;
            }

            await Page.Message(context, StatusCodes.Status400BadRequest, "That Did Not Work", exception.Message, ("/", "Back"));
        }
    }

    // Recognizes the logged-in user, and renews a cookie that is used.
    private async Task Recognize(HttpContext context)
    {
        if (context.Request.Cookies[cookies.Session] is { } secret
            && await sessions.Find(secret, context.RequestAborted) is { } session
            && await users.Find(session.UserId, context.RequestAborted) is { } user)
        {
            if (await sessions.Renew(session, context.RequestAborted))
            {
                context.Response.Cookies.Append(cookies.Session, secret, cookies.Options(sessions.CookieLifetime));
            }

            context.Items[typeof(Viewer)] = new Viewer(user, session, await access.For(user.Id, context.RequestAborted));
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id)], "portal"));
        }
    }

    // Lets a browser on this computer administer, and answers any other request itself.
    private async Task<bool> AdmitLocal(HttpContext context)
    {
        HttpRequest request = context.Request;

        // Another name or a proxy's header means the request did not come straight from a browser here:
        // a website whose name points at this computer, or something forwarding to the wrong port.
        if (!localNames.Contains(request.Host.Host, StringComparer.OrdinalIgnoreCase)
            || forwarding.Append(config.ClientIpHeader).Any(header => header is { Length: > 0 } && request.Headers.ContainsKey(header)))
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "Refused", $"Only a browser on this computer, at {config.LocalUrl}.");
            return false;
        }

        if (!await accounts.IsLocalAdminEnabled(context.RequestAborted))
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "Local Admin Is Off", "Log in with an administrator account.", ($"{config.PortalUrl}/?dialog=login", "Login"));
            return false;
        }

        if (IsFile(request))
        {
            return true;
        }

        // Only the cover and Admin are here: accounts log in and open modules at the portal's public addresses.
        if (request.Path.StartsWithSegments(reserved, out PathString rest))
        {
            if (!localApis.Contains((rest.Value ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()))
            {
                await Replies.Refused("This is not done at the local address.", StatusCodes.Status403Forbidden).ExecuteAsync(context);
                return false;
            }
        }
        else if (request.Path != "/")
        {
            context.Response.Redirect("/");
            return false;
        }

        context.Items[typeof(Viewer)] = new Viewer(null, null, new Access { Held = [HeldRole.Admin] });
        if (IsChange(request) && !IsFromWebApp(request))
        {
            await Refuse(context);
            return false;
        }

        return true;
    }

    // What the portal's own API lets through.
    private async Task<bool> AdmitApi(HttpContext context, PathString rest)
    {
        HttpRequest request = context.Request;
        string name = (rest.Value ?? string.Empty).Trim('/');
        Viewer? viewer = Viewer.Of(context);
        bool isAdmin = viewer?.Access.IsAdmin == true;

        // Also without a login, so that no other site can log a browser in.
        if (IsChange(request) && !IsFromWebApp(request))
        {
            await Refuse(context);
            return false;
        }

        if (maintenance.IsClosed && !isAdmin && !maintenanceApis.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            await Replies.Refused(maintenance.Notice, StatusCodes.Status503ServiceUnavailable).ExecuteAsync(context);
            return false;
        }

        bool isOpen = openApis.Contains(name, StringComparer.OrdinalIgnoreCase)
            || rest.StartsWithSegments("/avatar")
            || rest.StartsWithSegments("/people");
        if (viewer is null && !isOpen)
        {
            await Replies.Refused("Log in and try again.", StatusCodes.Status401Unauthorized).ExecuteAsync(context);
            return false;
        }

        if (rest.StartsWithSegments("/admin") && !isAdmin)
        {
            await Replies.Refused("Only administrators can do this.", StatusCodes.Status403Forbidden).ExecuteAsync(context);
            return false;
        }

        return true;
    }

    // The portal's pages are the web app, the same for everyone: what they show comes from the API, which refuses.
    private async Task<bool> AdmitPage(HttpContext context)
    {
        if (Viewer.Of(context) is not null && IsChange(context.Request) && !IsOwnOrigin(context.Request))
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "Refused", "This request came from another site.");
            return false;
        }

        return true;
    }

    // Decides who gets through to a module, and hands it the request.
    private async Task Hand(HttpContext context, RequestDelegate next, AppRecord app, string subdomain)
    {
        HttpRequest request = context.Request;
        Viewer? viewer = Viewer.Of(context);
        bool isPublic = app.Manifest.Open || PublicPaths.Matches(app.Manifest.PublicPaths, request.Path.Value ?? "/");
        if (viewer is not null && (IsChange(request) || IsUpgrade(context)) && !IsOwnOrigin(request))
        {
            // Another site, which includes another subdomain, may not act with the visitor's login.
            if (!isPublic)
            {
                await Page.Message(context, StatusCodes.Status403Forbidden, "Refused", "This request came from another site.");
                return;
            }

            viewer = null;
            context.Items.Remove(typeof(Viewer));
            context.User = new ClaimsPrincipal(new ClaimsIdentity());
        }

        bool allowed = viewer?.Access.CanOpen(app.Manifest) == true;

        // The web app answers in the module's place where it asks for a dialog, such as an invite's, and where the
        // visitor may not open it, to ask for a login or say that there is no access. The module never sees either.
        if (IsPage(context) && (request.Query.ContainsKey("dialog") || (!isPublic && !allowed && !maintenance.IsClosed)))
        {
            request.Path = "/index.html";
            await Pass(context, next);
            return;
        }

        // Every module is closed to all, admins too, so that nothing writes to its data.
        if (maintenance.IsClosed)
        {
            await Unavailable(context, "Maintenance", maintenance.Notice);
            return;
        }

        if (!isPublic && !allowed)
        {
            if (viewer is null)
            {
                await Replies.Refused("Log in and try again.", StatusCodes.Status401Unauthorized).ExecuteAsync(context);
            }
            else
            {
                await Replies.Refused($"Your account has no access to {app.Manifest.Name}.", StatusCodes.Status403Forbidden).ExecuteAsync(context);
            }

            return;
        }

        if (!app.IsEnabled)
        {
            await Unavailable(context, "Disabled", $"{app.Manifest.Name} is disabled.");
            return;
        }

        using IDisposable? inside = states.Of(app.Id).Enter(context.Abort);
        if (inside is null)
        {
            context.Response.Headers.RetryAfter = "5";
            await Unavailable(context, "One Moment", $"{app.Manifest.Name} is not running.", 5);
            return;
        }

        context.Items[typeof(PortalIdentity)] = new PortalIdentity
        {
            PortalUrl = config.PortalUrl,
            AppUrl = config.Url(subdomain),
            User = allowed ? viewer!.Access.Describe(viewer.User!, app.Manifest) : null,
        };
        context.Items[ModuleMatcherPolicy.Served] = app.Id;

        using IDisposable? registration = allowed ? connections.Register(viewer!.User!.Id, viewer.Session!.Id, context.Abort) : null;
        using IDisposable log = logs.Enter(app.Id);
        try
        {
            await next(context);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Module {Id} failed to answer {Method} {Path}.", app.Id, request.Method, request.Path.Value);
            if (context.Response.HasStarted)
            {
                context.Abort();
                return;
            }

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        }
    }

    // A module's pages say why there is nothing to see, and its API says the same in its own way.
    private Task Unavailable(HttpContext context, string title, string text, int? refresh = null)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (IsPage(context))
        {
            return Page.Message(context, StatusCodes.Status503ServiceUnavailable, title, text, ($"{config.PortalUrl}/", "Home"), refresh);
        }

        return Replies.Refused(text, StatusCodes.Status503ServiceUnavailable).ExecuteAsync(context);
    }

    private bool IsPage(HttpContext context)
        => (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            && !IsUpgrade(context)
            && context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

    private bool IsUpgrade(HttpContext context)
        => context.WebSockets.IsWebSocketRequest || context.Request.Headers.Upgrade.Count > 0 || HttpMethods.IsConnect(context.Request.Method);

    private bool IsChange(HttpRequest request)
        => !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) && !HttpMethods.IsOptions(request.Method);

    // A browser names the page a change is sent from, which has to be of the very address it is sent to.
    private bool IsOwnOrigin(HttpRequest request)
        => string.Equals(request.Headers.Origin.ToString(), Address(request), StringComparison.OrdinalIgnoreCase);

    // Nor can another site add a header of its own.
    private bool IsFromWebApp(HttpRequest request)
        => request.Headers[ApiHeader] == "1" && IsOwnOrigin(request);

    private string Address(HttpRequest request)
        => $"{request.Scheme}://{request.Host.Value}";

    private Task Refuse(HttpContext context)
        => Replies.Refused("Reload the page and try again.").ExecuteAsync(context);
}
