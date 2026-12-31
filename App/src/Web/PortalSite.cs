namespace Markwardt.Portal;

/// <summary>
/// What every request to the portal goes through: who it is, what they may open, and that a change was really asked for by them.
/// A request on the local port is an administrator without signing in.
/// </summary>
internal interface IPortalSite
{
    /// <summary>Handles a request.</summary>
    Task Invoke(HttpContext context, RequestDelegate next);
}

/// <inheritdoc />
internal sealed class PortalSite(ISessionStore sessions, IUserStore users, IAccessService access, IAccountService accounts, IAvatarStore avatars, IPortalCookies cookies, IClientFiles files, IMaintenance maintenance, PortalConfig config) : IPortalSite
{
    private readonly string[] openPages = ["/login", "/logout", "/forgot", "/password", "/signup", "/confirm", "/invite", "/privacy", "/terms"];

    private readonly string[] openApis = ["/api/me", "/api/session", "/api/session/passkey", "/api/passkey/options", "/api/forgot", "/api/password", "/api/confirm", "/api/signup", "/api/invite", "/api/pages/privacy", "/api/pages/terms"];

    // What an admin needs to sign in and out while the portal is in maintenance.
    private readonly string[] maintenancePages = ["/login", "/logout"];

    private readonly string[] maintenanceApis = ["/api/me", "/api/session", "/api/session/passkey", "/api/passkey/options"];

    private readonly string[] localNames = ["localhost", "127.0.0.1", "[::1]"];

    private readonly string[] forwarding = ["Forwarded", "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Real-IP"];

    /// <summary>Gets the header the web app puts on every change, which no other site can without being allowed to.</summary>
    public static string ApiHeader { get; } = "X-Portal";

    /// <inheritdoc />
    public async Task Invoke(HttpContext context, RequestDelegate next)
    {
        // What the portal is sent is small, and much of it can be sent by anyone.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = context.Request.Path == "/api/account/avatar" ? avatars.MaximumBytes : 64 * 1024;
        }

        bool local = context.Connection.LocalPort == config.LocalPort;
        IHeaderDictionary headers = context.Response.Headers;
        headers.CacheControl = "no-cache, no-store";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        if (config.IsSecure && !local)
        {
            headers.StrictTransportSecurity = "max-age=31536000";
        }

        HttpRequest request = context.Request;
        bool isApi = request.Path.StartsWithSegments("/api");

        // The web app's own files hold nothing that is anyone's.
        bool isFile = !isApi && (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) && request.Path.Value is { Length: > 1 } path && files.GetFileInfo(path).Exists;
        if (!(local ? await AdmitLocal(context, isFile) : isFile || await AdmitVisitor(context)))
        {
            return;
        }

        try
        {
            await next(context);
        }
        catch (PortalException exception) when (!context.Response.HasStarted)
        {
            if (isApi)
            {
                await Replies.Refused(exception.Message).ExecuteAsync(context);
                return;
            }

            await Page.Message(context, StatusCodes.Status400BadRequest, "That Did Not Work", exception.Message, ("/", "Back"));
        }
    }

    // Lets a browser on this computer administer, and answers any other request itself.
    private async Task<bool> AdmitLocal(HttpContext context, bool isFile)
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
            await Page.Message(context, StatusCodes.Status403Forbidden, "Local Admin Is Off", "Sign in with an administrator account.", ($"{config.PortalUrl}/", "Sign In"));
            return false;
        }

        if (isFile)
        {
            return true;
        }

        // Accounts sign in and open apps at the portal's public address, not here.
        if (request.Path != "/" && !request.Path.StartsWithSegments("/admin") && request.Path != "/api/me" && !request.Path.StartsWithSegments("/api/admin")
            && !request.Path.StartsWithSegments(PortalProtocol.ReservedPath))
        {
            context.Response.Redirect("/");
            return false;
        }

        context.Items[typeof(Viewer)] = new Viewer(null, null, new Access { Held = [HeldRole.Admin] });
        if (IsChange(request) && !IsFromWebApp(request, $"http://{request.Host.Value}"))
        {
            await Refuse(context);
            return false;
        }

        return true;
    }

    // Recognizes the signed-in user, and answers the request itself when they may not go on.
    private async Task<bool> AdmitVisitor(HttpContext context)
    {
        HttpRequest request = context.Request;
        if (request.Cookies[cookies.Session] is { } secret
            && await sessions.Find(secret, context.RequestAborted) is { Parent: null, AppId: null } session
            && await users.Find(session.UserId, context.RequestAborted) is { } user)
        {
            if (await sessions.Renew(session, context.RequestAborted))
            {
                context.Response.Cookies.Append(cookies.Session, secret, cookies.Options(sessions.CookieLifetime));
            }

            context.Items[typeof(Viewer)] = new Viewer(user, session, await access.For(user.Id, context.RequestAborted));
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id)], "portal"));
        }

        Viewer? viewer = Viewer.Of(context);
        bool isAdmin = viewer?.Access.IsAdmin == true;
        if (maintenance.IsClosed && !isAdmin && !IsOpenInMaintenance(context))
        {
            if (request.Path.StartsWithSegments("/api") || request.Path.StartsWithSegments(PortalProtocol.ReservedPath))
            {
                await Replies.Refused(maintenance.Notice, StatusCodes.Status503ServiceUnavailable).ExecuteAsync(context);
                return false;
            }

            await Page.Message(context, StatusCodes.Status503ServiceUnavailable, "Maintenance", maintenance.Notice, ("/login", "Admin Sign In"));
            return false;
        }

        if (request.Path.StartsWithSegments("/api"))
        {
            if (IsChange(request) && !IsFromWebApp(request, config.PortalUrl))
            {
                await Refuse(context);
                return false;
            }

            if (viewer is null && !openApis.Any(path => request.Path == path))
            {
                await Replies.Refused("Sign in and try again.", StatusCodes.Status401Unauthorized).ExecuteAsync(context);
                return false;
            }

            if (request.Path.StartsWithSegments("/api/admin") && !isAdmin)
            {
                await Replies.Refused("Only administrators can do this.", StatusCodes.Status403Forbidden).ExecuteAsync(context);
                return false;
            }

            return true;
        }

        // These answer a visitor too, and check a change themselves.
        if (request.Path.StartsWithSegments(PortalProtocol.ReservedPath))
        {
            return true;
        }

        // A module may ask whether this browser is signed in without sending it to do so.
        bool isOpen = openPages.Any(path => request.Path.StartsWithSegments(path)) || request.Path == "/authorize" && request.Query["silent"] == "1";
        if (viewer is null && !isOpen)
        {
            if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
            {
                await Page.Message(context, StatusCodes.Status401Unauthorized, "Signed Out", "Sign in and try again.", ("/login", "Sign In"));
                return false;
            }

            context.Response.Redirect($"/login?return={Uri.EscapeDataString(request.Path + request.QueryString)}");
            return false;
        }

        if (request.Path.StartsWithSegments("/admin") && !isAdmin)
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "No Access", "Only administrators can open this.", ("/", "Modules"));
            return false;
        }

        return true;
    }

    private bool IsOpenInMaintenance(HttpContext context)
    {
        PathString path = context.Request.Path;
        if (path.StartsWithSegments("/api"))
        {
            // A change still has to come from the portal's own pages.
            return maintenanceApis.Any(open => path == open) && (!IsChange(context.Request) || IsFromWebApp(context.Request, config.PortalUrl));
        }

        // The frame of the sign-in page asks who is looking.
        return maintenancePages.Any(open => path.StartsWithSegments(open)) || (path == $"{PortalProtocol.ReservedPath}/me" && !IsChange(context.Request));
    }

    private bool IsChange(HttpRequest request)
        => !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method);

    // A browser names the page every change is sent from, and lets no other site add a header of its own.
    private bool IsFromWebApp(HttpRequest request, string origin)
        => request.Headers[ApiHeader] == "1" && string.Equals(request.Headers.Origin.ToString(), origin, StringComparison.OrdinalIgnoreCase);

    private Task Refuse(HttpContext context)
        => Replies.Refused("Reload the page and try again.").ExecuteAsync(context);
}
