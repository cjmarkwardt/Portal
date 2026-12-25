namespace Markwardt.Portal;

/// <summary>
/// What every request to the portal's own host goes through: who it is, what they may open, and that a change was really asked for by them.
/// </summary>
internal interface IPortalSite
{
    /// <summary>Handles a request.</summary>
    Task Invoke(HttpContext context, RequestDelegate next);
}

/// <inheritdoc />
internal sealed class PortalSite(ISessionStore sessions, IUserStore users, IAccessService access, IAntiforgery antiforgery, IFlash flash, IPortalCookies cookies, PortalConfig config) : IPortalSite
{
    private readonly string[] open = ["/login", "/logout", "/forgot", "/password"];

    /// <inheritdoc />
    public async Task Invoke(HttpContext context, RequestDelegate next)
    {
        // The portal's own forms are small, and most can be sent by anyone.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = 64 * 1024;
        }

        HttpRequest request = context.Request;
        IHeaderDictionary headers = context.Response.Headers;
        // The values anti-forgery sets itself, which it otherwise warns about overriding.
        headers.CacheControl = "no-cache, no-store";
        headers.Pragma = "no-cache";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'";
        if (config.IsSecure)
        {
            headers.StrictTransportSecurity = "max-age=31536000";
        }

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
                return;
            }

            context.Response.Redirect($"/login?return={Uri.EscapeDataString(request.Path + request.QueryString)}");
            return;
        }

        if (request.Path.StartsWithSegments("/admin") && viewer?.Access.IsAdmin != true)
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "No access", "Only administrators can open this.", ("/", "Your apps"));
            return;
        }

        if (HttpMethods.IsPost(request.Method) && !await IsOwnForm(context))
        {
            await Page.Message(context, StatusCodes.Status400BadRequest, "Refused", "The form was not accepted. Open the page again and retry.", ("/", "Back to the portal"));
            return;
        }

        try
        {
            await next(context);
        }
        catch (PortalException exception) when (!context.Response.HasStarted)
        {
            if (viewer is not null && Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out Uri? from))
            {
                flash.Set(context, exception.Message, error: true);
                context.Response.Redirect(LocalPath.Of(from.PathAndQuery));
                return;
            }

            await Page.Message(context, StatusCodes.Status400BadRequest, "That did not work", exception.Message, ("/", "Back to the portal"));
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
