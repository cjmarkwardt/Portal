namespace Markwardt.Portal;

/// <summary>
/// The list of one's apps and one's own account.
/// </summary>
internal sealed class UserPages(IAccountService accounts, IAppStore apps, IPasswords passwords, IFlash flash, IPortalCookies cookies, PortalConfig config) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/", Home);
        endpoints.MapGet("/account", Account);
        endpoints.MapPost("/account/password", ChangePassword);
        endpoints.MapPost("/account/signout", SignOutEverywhere);
    }

    private async Task Home(HttpContext context)
    {
        Viewer viewer = Viewer.Of(context)!;
        List<Html> tiles = [.. (await apps.List(context.RequestAborted))
            .Where(app => viewer.Access.CanOpen(app.Id))
            .Select(app => Html.Of($"""<a class="card" href="{config.Url(app.Subdomain)}/"><h2>{app.Manifest.Name}</h2><span class="muted">{app.Manifest.Description}</span></a>"""))];
        Html empty = viewer.Access.IsAdmin
            ? Html.Of($"""<div class="card"><p>No apps yet. <a href="/admin/apps">Add one</a>.</p></div>""")
            : Html.Of($"""<div class="card"><p>You have no apps yet. An administrator can give you access.</p></div>""");
        await Page.Write(context, "Your apps", tiles.Count == 0 ? empty : Html.Of($"""<div class="tiles">{tiles}</div>"""));
    }

    private Task Account(HttpContext context)
    {
        Viewer viewer = Viewer.Of(context)!;
        string roles = viewer.Access.Roles.Count == 0 ? "none" : string.Join(", ", viewer.Access.Roles);
        Html password = Page.Form(context, "/account/password", Html.Of($"""
            <input type="hidden" name="username" autocomplete="username" value="{viewer.User!.Email}">
            {Page.Field("Current password", "current", "password", autocomplete: "current-password")}
            {Page.Field($"New password (at least {passwords.MinimumLength} characters)", "password", "password", autocomplete: "new-password")}
            {Page.Field("The same again", "again", "password", autocomplete: "new-password")}
            <button>Change password</button>
            """));
        return Page.Write(context, "Your account", Html.Of($"""
            <div class="card"><p>{viewer.User.Email}<br><span class="muted">Roles: {roles}</span></p></div>
            <div class="card"><h2>Password</h2><p class="muted">Changing it signs you out everywhere else.</p>{password}</div>
            <div class="card"><h2>Sessions</h2><p class="muted">Ends every sign-in of your account, this one included.</p>{Page.Form(context, "/account/signout", Html.Of($"""<button class="danger">Sign out everywhere</button>"""))}</div>
            """));
    }

    private async Task ChangePassword(HttpContext context)
    {
        Viewer viewer = Viewer.Of(context)!;
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        if (form["password"].ToString() != form["again"].ToString())
        {
            throw new PortalException("The two passwords differ.");
        }

        await accounts.ChangePassword(viewer.User!.Id, form["current"].ToString(), form["password"].ToString(), viewer.Session!.Id, context.RequestAborted);
        flash.Set(context, "Your password was changed, and other sessions were signed out.");
        context.Response.Redirect("/account");
    }

    private async Task SignOutEverywhere(HttpContext context)
    {
        await accounts.SignOutEverywhere(Viewer.Of(context)!.User!.Id, context.RequestAborted);
        context.Response.Cookies.Delete(cookies.Session, cookies.Options());
        context.Response.Redirect("/login");
    }
}
