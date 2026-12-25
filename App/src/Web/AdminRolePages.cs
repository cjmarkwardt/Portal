namespace Markwardt.Portal;

/// <summary>
/// The administrator's pages about roles and what they grant.
/// </summary>
internal sealed class AdminRolePages(IAccountService accounts, IRoleStore roles, IAppStore apps, IFlash flash) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/roles", List);
        endpoints.MapPost("/admin/roles", Add);
        endpoints.MapGet("/admin/roles/{id:long}", Show);
        endpoints.MapPost("/admin/roles/{id:long}/name", Rename);
        endpoints.MapPost("/admin/roles/{id:long}/grants", SetGrants);
        endpoints.MapPost("/admin/roles/{id:long}/delete", Delete);
    }

    private async Task List(HttpContext context)
    {
        List<Html> rows = [.. (await roles.List(context.RequestAborted)).Select(role => role.IsAdmin
            ? Html.Of($"""<tr><td>{role.Name} <span class="muted">can do everything</span></td></tr>""")
            : Html.Of($"""<tr><td><a href="/admin/roles/{role.Id}">{role.Name}</a></td></tr>"""))];
        Html add = Page.Form(context, "/admin/roles", Html.Of($"""{Page.Field("Name", "name")}<button>Add role</button>"""));
        await Page.Write(context, "Roles", Html.Of($"""<div class="card"><table>{rows}</table></div><div class="card"><h2>New role</h2>{add}</div>"""));
    }

    private async Task Add(HttpContext context)
    {
        await accounts.AddRole((await context.Request.ReadFormAsync(context.RequestAborted))["name"].ToString(), context.RequestAborted);
        flash.Set(context, "Role added.");
        context.Response.Redirect("/admin/roles");
    }

    private async Task Show(HttpContext context, long id)
    {
        CancellationToken cancellation = context.RequestAborted;
        if ((await roles.List(cancellation)).FirstOrDefault(role => role.Id == id && !role.IsAdmin) is not { } role)
        {
            await Page.Message(context, StatusCodes.Status404NotFound, "No such role", "That role cannot be edited.", ("/admin/roles", "All roles"));
            return;
        }

        HashSet<Grant> granted = [.. await roles.Grants(id, cancellation)];
        List<Html> blocks = [.. (await apps.List(cancellation)).Select(app => Html.Of($"""
            <fieldset><legend>{app.Manifest.Name}</legend>
            {Page.Check("Access (without it the app is hidden and closed)", "grant", $"{app.Id}:{Grant.Access}", granted.Contains(new Grant(app.Id, Grant.Access)))}
            {app.Manifest.Permissions.Select(permission => Page.Check(permission.Name, "grant", $"{app.Id}:{permission.Id}", granted.Contains(new Grant(app.Id, permission.Id))))}
            </fieldset>
            """))];
        Html grants = blocks.Count == 0
            ? Html.Of($"""<p class="muted">No apps are installed.</p>""")
            : Page.Form(context, $"/admin/roles/{id}/grants", Html.Of($"""{blocks}<button>Save permissions</button>"""));
        await Page.Write(context, role.Name, Html.Of($"""
            <div class="card"><h2>Permissions</h2>{grants}</div>
            <div class="card"><h2>Name</h2>{Page.Form(context, $"/admin/roles/{id}/name", Html.Of($"""{Page.Field("Name", "name", value: role.Name)}<button>Rename</button>"""))}</div>
            <div class="card"><h2>Delete</h2>{Page.Form(context, $"/admin/roles/{id}/delete", Html.Of($"""<button class="danger">Delete this role</button>"""))}</div>
            """));
    }

    private async Task Rename(HttpContext context, long id)
    {
        await accounts.RenameRole(id, (await context.Request.ReadFormAsync(context.RequestAborted))["name"].ToString(), context.RequestAborted);
        flash.Set(context, "Renamed.");
        context.Response.Redirect($"/admin/roles/{id}");
    }

    private async Task SetGrants(HttpContext context, long id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        List<Grant> grants = [.. form["grant"].ToArray().OfType<string>().Select(value => value.Split(':')).Where(parts => parts.Length == 2).Select(parts => new Grant(parts[0], parts[1]))];
        await accounts.SetGrants(id, grants, context.RequestAborted);
        flash.Set(context, "Permissions saved.");
        context.Response.Redirect($"/admin/roles/{id}");
    }

    private async Task Delete(HttpContext context, long id)
    {
        await accounts.DeleteRole(id, context.RequestAborted);
        flash.Set(context, "Deleted.");
        context.Response.Redirect("/admin/roles");
    }
}
