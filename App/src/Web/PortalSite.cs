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
internal sealed class PortalSite(ISessionStore sessions, IUserStore users, IAccessService access, IAccountService accounts, IAntiforgery antiforgery, IFlash flash, IPortalCookies cookies, PortalConfig config) : IPortalSite
{
    private readonly string[] open = ["/login", "/logout", "/forgot", "/password"];

    private readonly string[] localNames = ["localhost", "127.0.0.1", "[::1]"];

    private readonly string[] forwarding = ["Forwarded", "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Real-IP"];

    /// <inheritdoc />
    public async Task Invoke(HttpContext context, RequestDelegate next)
    {
        // The portal's own forms are small, and most can be sent by anyone.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = 64 * 1024;
        }

        bool local = context.Connection.LocalPort == config.LocalPort;
        IHeaderDictionary headers = context.Response.Headers;
        // The values anti-forgery sets itself, which it otherwise warns about overriding.
        headers.CacheControl = "no-cache, no-store";
        headers.Pragma = "no-cache";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'";
        if (config.IsSecure && !local)
        {
            headers.StrictTransportSecurity = "max-age=31536000";
        }

        if (!(local ? await AdmitLocal(context) : await AdmitVisitor(context)))
        {
            return;
        }

        try
        {
            await next(context);
        }
        catch (PortalException exception) when (!context.Response.HasStarted)
        {
            if (Viewer.Of(context) is not null && Uri.TryCreate(context.Request.Headers.Referer.ToString(), UriKind.Absolute, out Uri? from))
            {
                flash.Set(context, exception.Message, error: true);
                context.Response.Redirect(LocalPath.Of(from.PathAndQuery));
                return;
            }

            await Page.Message(context, StatusCodes.Status400BadRequest, "That did not work", exception.Message, ("/", "Back to the portal"));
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
            await Page.Message(context, StatusCodes.Status403Forbidden, "Refused", $"Local administration is only for a browser on this computer, at {config.LocalUrl}.");
            return false;
        }

        if (!await accounts.IsLocalAdminEnabled(context.RequestAborted))
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "Local admin is off", "Sign in with an administrator account.", ($"{config.PortalUrl}/", "Sign in"));
            return false;
        }

        // Accounts sign in and open apps at the portal's public address, not here.
        if (request.Path != "/" && !request.Path.StartsWithSegments("/admin"))
        {
            context.Response.Redirect("/");
            return false;
        }

        context.Items[typeof(Viewer)] = new Viewer(null, null, new Access { IsAdmin = true });
        if (HttpMethods.IsPost(request.Method) && !await IsLocalForm(context))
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
        bool isOpen = open.Any(path => request.Path.StartsWithSegments(path));
        if (viewer is null && !isOpen)
        {
            if (!HttpMethods.IsGet(request.Method))
            {
                await Page.Message(context, StatusCodes.Status401Unauthorized, "Signed out", "Sign in and try again.", ("/login", "Sign in"));
                return false;
            }

            context.Response.Redirect($"/login?return={Uri.EscapeDataString(request.Path + request.QueryString)}");
            return false;
        }

        if (request.Path.StartsWithSegments("/admin") && viewer?.Access.IsAdmin != true)
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "No access", "Only administrators can open this.", ("/", "Your apps"));
            return false;
        }

        if (HttpMethods.IsPost(request.Method) && !await IsOwnForm(context))
        {
            await Refuse(context);
            return false;
        }

        return true;
    }

    private Task Refuse(HttpContext context)
        => Page.Message(context, StatusCodes.Status400BadRequest, "Refused", "The form was not accepted. Open the page again and retry.", ("/", "Back to the portal"));

    // There is no session to tie a token to here, and a browser names the page every form is sent from.
    private async Task<bool> IsLocalForm(HttpContext context)
    {
        HttpRequest request = context.Request;
        try
        {
            if (!string.Equals(request.Headers.Origin.ToString(), $"http://{request.Host.Value}", StringComparison.OrdinalIgnoreCase) || !request.HasFormContentType)
            {
                return false;
            }

            await request.ReadFormAsync(context.RequestAborted);
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException)
        {
            return false;
        }
    }

    private async Task<bool> IsOwnForm(HttpContext context)
    {
        string origin = context.Request.Headers.Origin.ToString();
        try
        {
            return (origin.Length == 0 || string.Equals(origin, config.PortalUrl, StringComparison.OrdinalIgnoreCase))
                && context.Request.HasFormContentType
                && await antiforgery.IsRequestValidAsync(context);
        }
        catch (Exception exception) when (exception is AntiforgeryValidationException or IOException or InvalidDataException or InvalidOperationException)
        {
            // A form that is too large or cut off is not one of the portal's.
            return false;
        }
    }
}
