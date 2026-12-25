namespace Markwardt.Portal;

/// <summary>
/// Signing in and out, choosing a password by a link, and handing a sign-in to an app.
/// </summary>
internal sealed class AuthPages(
    IAccountService accounts,
    ISessionStore sessions,
    IAppStore apps,
    IAuthorizationCodes codes,
    IPasswords passwords,
    ILoginThrottle throttle,
    IPortalCookies cookies,
    PortalConfig config) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/login", ShowLogin);
        endpoints.MapPost("/login", SignIn);
        endpoints.MapGet("/logout", ShowLogout);
        endpoints.MapPost("/logout", SignOut);
        endpoints.MapGet("/forgot", (HttpContext context) => ShowForgot(context));
        endpoints.MapPost("/forgot", Forgot);
        endpoints.MapGet("/password", (HttpContext context) => ShowPassword(context, context.Request.Query["token"].ToString(), null));
        endpoints.MapPost("/password", SetPassword);
        endpoints.MapGet("/authorize", Authorize);
    }

    private Task ShowLogin(HttpContext context)
    {
        if (Viewer.Of(context) is not null)
        {
            context.Response.Redirect(LocalPath.Of(context.Request.Query["return"].ToString()));
            return Task.CompletedTask;
        }

        return Login(context, context.Request.Query["return"].ToString(), string.Empty, null);
    }

    private Task Login(HttpContext context, string back, string email, string? error)
    {
        Html problem = error is null ? Html.Empty : Html.Of($"""<p class="bad" role="alert">{error}</p>""");
        Html form = Page.Form(context, "/login", Html.Of($"""
            <input type="hidden" name="return" value="{LocalPath.Of(back)}">
            {Page.Field("Email", "email", "email", email, autocomplete: "username")}
            {Page.Field("Password", "password", "password", autocomplete: "current-password")}
            <button>Sign in</button>
            """));
        return Page.Write(context, "Sign in", Html.Of($"""<div class="card">{problem}{form}<p><a href="/forgot">Forgot your password?</a></p></div>"""), error is null ? 200 : 401, narrow: true);
    }

    private async Task SignIn(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        string email = form["email"].ToString();
        string back = LocalPath.Of(form["return"].ToString());
        string secret;
        try
        {
            secret = await accounts.SignIn(email, form["password"].ToString(), context.Connection.RemoteIpAddress?.ToString() ?? string.Empty, context.RequestAborted);
        }
        catch (PortalException exception)
        {
            await Login(context, back, email, exception.Message);
            return;
        }

        context.Response.Cookies.Append(cookies.Session, secret, cookies.Options(sessions.CookieLifetime));
        context.Response.Redirect(back);
    }

    private Task ShowLogout(HttpContext context)
    {
        if (Viewer.Of(context) is null)
        {
            context.Response.Redirect("/login");
            return Task.CompletedTask;
        }

        return Page.Write(context, "Sign out", Html.Of($"""<div class="card"><p>This signs you out of the portal and its apps in this browser.</p>{Page.Form(context, "/logout", Html.Of($"<button>Sign out</button>"))}</div>"""), narrow: true);
    }

    private async Task SignOut(HttpContext context)
    {
        if (Viewer.Of(context) is { } viewer)
        {
            await accounts.SignOut(viewer.Session!, context.RequestAborted);
        }

        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        context.Response.Redirect("/login");
    }

    private Task ShowForgot(HttpContext context, bool sent = false)
    {
        Html body = sent
            ? Html.Of($"""<div class="card"><p>If that address has an account that can be reset by email, a link is on its way. Administrators reset their password on the portal's machine.</p><p><a href="/login">Sign in</a></p></div>""")
            : Html.Of($"""<div class="card">{Page.Form(context, "/forgot", Html.Of($"""{Page.Field("Email", "email", "email", autocomplete: "username")}<button>Send a reset link</button>"""))}</div>""");
        return Page.Write(context, "Reset password", body, narrow: true);
    }

    private async Task Forgot(HttpContext context)
    {
        string email = (await context.Request.ReadFormAsync(context.RequestAborted))["email"].ToString().Trim();
        string address = $"reset:{context.Connection.RemoteIpAddress}";

        // Each request can send a message, so they are limited like failed sign-ins, and the answer is always the same.
        if (email.Length <= 254 && throttle.IsAllowed($"reset:{email}", address))
        {
            throttle.Fail($"reset:{email}", address);
            await accounts.RequestReset(email, context.RequestAborted);
        }

        await ShowForgot(context, sent: true);
    }

    private async Task ShowPassword(HttpContext context, string token, string? error)
    {
        if (await accounts.FindByLink(token, context.RequestAborted) is not { } user)
        {
            await Page.Message(context, StatusCodes.Status400BadRequest, "Link expired", "This link no longer works. Ask for a new one.", ("/login", "Sign in"));
            return;
        }

        Html problem = error is null ? Html.Empty : Html.Of($"""<p class="bad" role="alert">{error}</p>""");
        Html form = Page.Form(context, "/password", Html.Of($"""
            <input type="hidden" name="token" value="{token}">
            <input type="hidden" name="username" autocomplete="username" value="{user.Email}">
            {Page.Field($"New password (at least {passwords.MinimumLength} characters)", "password", "password", autocomplete: "new-password")}
            {Page.Field("The same again", "again", "password", autocomplete: "new-password")}
            <button>Save password</button>
            """));
        await Page.Write(context, "Choose a password", Html.Of($"""<div class="card"><p class="muted">{user.Email}</p>{problem}{form}</div>"""), narrow: true);
    }

    private async Task SetPassword(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        string token = form["token"].ToString();
        User? owner = await accounts.FindByLink(token, context.RequestAborted);
        try
        {
            if (form["password"].ToString() != form["again"].ToString())
            {
                throw new PortalException("The two passwords differ.");
            }

            await accounts.UseLink(token, form["password"].ToString(), context.RequestAborted);
        }
        catch (PortalException exception)
        {
            await ShowPassword(context, token, exception.Message);
            return;
        }

        // Someone else's link, such as an invitation an administrator tries, leaves this browser signed in.
        if (Viewer.Of(context)?.User?.Id == owner?.Id)
        {
            context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        }

        await Page.Message(context, StatusCodes.Status200OK, "Password saved", "You can sign in now.", ("/login", "Sign in"));
    }

    private async Task Authorize(HttpContext context)
    {
        Viewer viewer = Viewer.Of(context)!;
        IQueryCollection query = context.Request.Query;
        string state = query["state"].ToString();
        if (await apps.Find(query["app"].ToString(), context.RequestAborted) is not { } app || state.Length is 0 or > 100 || !state.All(char.IsAsciiHexDigitLower))
        {
            await Page.Message(context, StatusCodes.Status400BadRequest, "Unknown app", "There is no such app.", ("/", "Your apps"));
            return;
        }

        if (!viewer.Access.CanOpen(app.Id))
        {
            await Page.Message(context, StatusCodes.Status403Forbidden, "No access", $"Your account has no access to {app.Manifest.Name}.", ("/", "Your apps"));
            return;
        }

        string code = codes.Issue(new AuthorizationCode(viewer.User!.Id, viewer.Session!.Id, app.Id, state));
        context.Response.Redirect($"{config.Url(app.Subdomain)}{PortalProtocol.ReservedPath}/callback?code={code}&return={Uri.EscapeDataString(LocalPath.Of(query["return"].ToString()))}");
    }
}
