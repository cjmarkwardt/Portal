namespace Markwardt.Portal;

/// <summary>
/// The administrator's pages about users.
/// </summary>
internal sealed class AdminUserPages(IAccountService accounts, IUserStore users, IRoleStore roles, IFlash flash) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/users", List);
        endpoints.MapPost("/admin/users", Invite);
        endpoints.MapGet("/admin/users/{id}", (HttpContext context, string id) => Show(context, id, null));
        endpoints.MapPost("/admin/users/{id}/email", (HttpContext context, string id) => Change(context, id, form => accounts.SetEmail(id, form["email"].ToString()), "Email saved."));
        endpoints.MapPost("/admin/users/{id}/roles", (HttpContext context, string id) => Change(context, id, form => accounts.SetRoles(id, Roles(form)), "Roles saved."));
        endpoints.MapPost("/admin/users/{id}/disable", (HttpContext context, string id) => Change(context, id, _ => accounts.SetDisabled(id, true), "Disabled."));
        endpoints.MapPost("/admin/users/{id}/enable", (HttpContext context, string id) => Change(context, id, _ => accounts.SetDisabled(id, false), "Enabled."));
        endpoints.MapPost("/admin/users/{id}/link", SendLink);
        endpoints.MapPost("/admin/users/{id}/delete", Delete);
    }

    private async Task List(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        List<Html> rows = [];
        foreach (User user in await users.List(cancellation))
        {
            string held = string.Join(", ", (await users.Roles(user.Id, cancellation)).Select(role => role.Name));
            string state = user.IsDisabled ? "Disabled" : user.PasswordHash is null ? "Invited" : "Active";
            rows.Add(Html.Of($"""<tr><td><a href="/admin/users/{user.Id}">{user.Email}</a></td><td>{held}</td><td>{state}</td></tr>"""));
        }

        Html invite = Page.Form(context, "/admin/users", Html.Of($"""
            {Page.Field("Email", "email", "email")}
            {await Boxes(new HashSet<long>(), cancellation)}
            <button>Invite</button>
            """));
        await Page.Write(context, "Users", Html.Of($"""
            <div class="card"><table><tr><th>Email</th><th>Roles</th><th>State</th></tr>{rows}</table></div>
            <div class="card"><h2>Invite someone</h2><p class="muted">They get a link to choose their own password.</p>{invite}</div>
            """));
    }

    private async Task Invite(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        string link = await accounts.Invite(form["email"].ToString(), Roles(form), context.RequestAborted);
        await Link(context, form["email"].ToString(), link);
    }

    private async Task Show(HttpContext context, string id, string? message)
    {
        CancellationToken cancellation = context.RequestAborted;
        if (await users.Find(id, cancellation) is not { } user)
        {
            await Page.Message(context, StatusCodes.Status404NotFound, "No such user", "That account does not exist.", ("/admin/users", "All users"));
            return;
        }

        string route = $"/admin/users/{user.Id}";
        HashSet<long> held = [.. (await users.Roles(user.Id, cancellation)).Select(role => role.Id)];
        Html state = user.IsDisabled
            ? Page.Button(context, $"{route}/enable", "Enable")
            : Html.Of($"""{Page.Button(context, $"{route}/link", user.PasswordHash is null ? "Send the invite again" : "Send a password link")}{Page.Button(context, $"{route}/disable", "Disable")}""");
        await Page.Write(context, user.Email, Html.Of($"""
            <div class="card">{state}</div>
            <div class="card"><h2>Email</h2>{Page.Form(context, $"{route}/email", Html.Of($"""{Page.Field("Email", "email", "email", user.Email)}<button>Save</button>"""))}</div>
            <div class="card"><h2>Roles</h2>{Page.Form(context, $"{route}/roles", Html.Of($"""{await Boxes(held, cancellation)}<button>Save</button>"""))}</div>
            <div class="card"><h2>Delete</h2><p class="muted">Apps keep whatever they stored about this user.</p>{Page.Form(context, $"{route}/delete", Html.Of($"""<button class="danger">Delete this account</button>"""))}</div>
            """));
    }

    private async Task<Html> Boxes(IReadOnlySet<long> held, CancellationToken cancellation)
        => Html.Join((await roles.List(cancellation)).Select(role => Page.Check(role.Name, "role", role.Id.ToString(CultureInfo.InvariantCulture), held.Contains(role.Id))));

    private long[] Roles(IFormCollection form)
        => [.. form["role"].ToArray().Select(value => long.TryParse(value, CultureInfo.InvariantCulture, out long id) ? id : 0).Where(id => id > 0)];

    private async Task Change(HttpContext context, string id, Func<IFormCollection, Task> action, string done)
    {
        await action(await context.Request.ReadFormAsync(context.RequestAborted));
        flash.Set(context, done);
        context.Response.Redirect($"/admin/users/{id}");
    }

    private async Task SendLink(HttpContext context, string id)
    {
        string link = await accounts.SendLink(id, context.RequestAborted);
        await Link(context, (await users.Find(id, context.RequestAborted))!.Email, link);
    }

    // Shown once, for passing on by hand when mail is not set up or does not arrive.
    private Task Link(HttpContext context, string email, string link)
        => Page.Write(context, "Password link", Html.Of($"""<div class="card"><p>A message to {email} is queued. You can also pass this link on yourself:</p><code class="link">{link}</code><p><a href="/admin/users">All users</a></p></div>"""));

    private async Task Delete(HttpContext context, string id)
    {
        await accounts.Delete(id, context.RequestAborted);
        flash.Set(context, "Deleted.");
        context.Response.Redirect("/admin/users");
    }
}
