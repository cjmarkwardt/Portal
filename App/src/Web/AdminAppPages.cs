namespace Markwardt.Portal;

/// <summary>
/// The administrator's pages about apps.
/// </summary>
internal sealed class AdminAppPages(IAppStore apps, IAppManager manager, IReachability reachability, ISudo sudo, IFlash flash, PortalConfig config) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/apps", List);
        endpoints.MapPost("/admin/apps", Add);
        endpoints.MapPost("/admin/apps/check", CheckAll);
        endpoints.MapGet("/admin/apps/{id}", (HttpContext context, string id) => Show(context, id));
        endpoints.MapPost("/admin/apps/{id}/start", (HttpContext context, string id) => Act(context, id, () => manager.Start(id), "Started."));
        endpoints.MapPost("/admin/apps/{id}/stop", (HttpContext context, string id) => Act(context, id, () => manager.Stop(id), "Stopped."));
        endpoints.MapPost("/admin/apps/{id}/restart", (HttpContext context, string id) => Act(context, id, () => manager.Start(id), "Restarted."));
        endpoints.MapPost("/admin/apps/{id}/check", Check);
        endpoints.MapPost("/admin/apps/{id}/update", Update);
        endpoints.MapPost("/admin/apps/{id}/subdomain", SetSubdomain);
        endpoints.MapPost("/admin/apps/{id}/sender", SetSender);
        endpoints.MapPost("/admin/apps/{id}/settings", SaveSettings);
        endpoints.MapPost("/admin/apps/{id}/delete", Delete);
    }

    private async Task List(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        List<Html> rows = [];
        foreach (AppRecord app in await apps.List(cancellation))
        {
            AppState state = await manager.State(app.Id, cancellation);
            Html update = app.HasUpdate
                ? Page.Form(context, $"/admin/apps/{app.Id}/update", Html.Of($"""{sudo.Field(context)}<button>Update to {app.LatestVersion}</button>"""), inline: true)
                : Html.Of($"""<span class="muted">up to date</span>""");
            Html error = app.Error is null ? Html.Empty : Html.Of($"""<div class="bad">{app.Error}</div>""");
            rows.Add(Html.Of($"""
                <tr><td><a href="/admin/apps/{app.Id}">{app.Manifest.Name}</a>{error}</td>
                <td><a href="{config.Url(app.Subdomain)}/">{config.Host(app.Subdomain)}</a></td>
                <td>{State(app, state)}</td><td>{app.Version}</td><td>{update}</td></tr>
                """));
        }

        Html table = rows.Count == 0
            ? Html.Of($"""<div class="card"><p>No apps are installed.</p></div>""")
            : Html.Of($"""<div class="card"><table><tr><th>App</th><th>Address</th><th>State</th><th>Version</th><th>Update</th></tr>{rows}</table>{Page.Button(context, "/admin/apps/check", "Check for updates")}</div>""");
        Html add = Page.Form(context, "/admin/apps", Html.Of($"""
            {Page.Field("GitHub repository", "repository", placeholder: "owner/name")}
            {Page.Field($"Subdomain of {config.Domain}", "subdomain")}
            {sudo.Field(context)}
            <button>Install the newest release</button>
            """));
        await Page.Write(context, "Apps", Html.Of($"""{table}<div class="card"><h2>Add an app</h2><p class="muted">Its code runs on this machine, so add only repositories you trust.</p>{add}</div>"""));
    }

    private async Task Add(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        await sudo.Require(context);
        string id = await manager.Add(form["repository"].ToString(), form["subdomain"].ToString(), context.RequestAborted);
        AppRecord app = (await apps.Find(id, context.RequestAborted))!;
        await Report(context, app, app.Error is null ? $"{app.Manifest.Name} {app.Version} is installed and running." : $"{app.Manifest.Name} is installed but did not start. {app.Error}", app.Error is not null);
        context.Response.Redirect($"/admin/apps/{id}");
    }

    private async Task CheckAll(HttpContext context)
    {
        await manager.CheckForUpdates(context.RequestAborted);
        flash.Set(context, "Looked for new releases.");
        context.Response.Redirect("/admin/apps");
    }

    private async Task Show(HttpContext context, string id)
    {
        CancellationToken cancellation = context.RequestAborted;
        if (await apps.Find(id, cancellation) is not { } app)
        {
            await Page.Message(context, StatusCodes.Status404NotFound, "No such app", "It is not installed.", ("/admin/apps", "All apps"));
            return;
        }

        string route = $"/admin/apps/{app.Id}";
        AppState state = await manager.State(app.Id, cancellation);
        IReadOnlyDictionary<string, string> saved = await apps.Settings(app.Id, cancellation);
        Html error = app.Error is null ? Html.Empty : Html.Of($"""<p class="bad">{app.Error}</p>""");
        Html update = app.HasUpdate
            ? Page.Form(context, $"{route}/update", Html.Of($"""{sudo.Field(context)}<button>Update to {app.LatestVersion}</button>"""))
            : Page.Button(context, $"{route}/check", "Check for updates");
        Html run = app.IsEnabled
            ? Html.Of($"""{Page.Button(context, $"{route}/restart", "Restart")}{Page.Button(context, $"{route}/stop", "Stop")}""")
            : Page.Button(context, $"{route}/start", "Start");

        Html settings = app.Manifest.Settings.Count == 0 ? Html.Empty : Html.Of($"""
            <div class="card"><h2>Settings</h2>{Page.Form(context, $"{route}/settings", Html.Of($"""{app.Manifest.Settings.Select(setting => Setting(setting, saved))}<button>Save and restart</button>"""))}</div>
            """);
        Html permissions = app.Manifest.Permissions.Count == 0
            ? Html.Of($"""<p class="muted">It offers only the access permission.</p>""")
            : Html.Of($"""<ul>{app.Manifest.Permissions.Select(permission => Html.Of($"""<li>{permission.Name} <span class="muted">{permission.Description}</span></li>"""))}</ul>""");

        Html body = Html.Of($"""
            <div class="card"><p>{app.Manifest.Description}</p>
            <p>{State(app, state)} · version {app.Version} · Portal.Sdk {app.SdkVersion ?? "unknown"}<br>
            <a href="{config.Url(app.Subdomain)}/">{config.Url(app.Subdomain)}</a><br><span class="muted">From {app.Repository}</span></p>
            {error}{run}{update}</div>
            {settings}
            <div class="card"><h2>Address</h2>{Page.Form(context, $"{route}/subdomain", Html.Of($"""{Page.Field($"Subdomain of {config.Domain}", "subdomain", value: app.Subdomain)}<button>Move</button>"""))}</div>
            <div class="card"><h2>Mail sender</h2><p class="muted">Empty uses the app's name and the address of the mail settings.</p>{Page.Form(context, $"{route}/sender", Html.Of($"""
                {Page.Field("Name", "name", value: app.SenderName ?? string.Empty, required: false, placeholder: app.Manifest.Name)}
                {Page.Field("Address", "address", "email", app.SenderAddress ?? string.Empty, required: false)}
                <button>Save</button>
                """))}</div>
            <div class="card"><h2>Permissions</h2>{permissions}<p><a href="/admin/roles">Grant them to roles</a></p></div>
            <div class="card"><h2>Log</h2><pre>{await manager.Log(app.Id, cancellation)}</pre></div>
            <div class="card"><h2>Delete</h2>{Page.Form(context, $"{route}/delete", Html.Of($"""
                {Page.Check("Also delete the app's data", "purge")}
                {sudo.Field(context)}
                <button class="danger">Delete {app.Manifest.Name}</button>
                """))}</div>
            """);
        await Page.Write(context, app.Manifest.Name, body);
    }

    private Html Setting(ManifestSetting setting, IReadOnlyDictionary<string, string> saved)
    {
        bool set = saved.TryGetValue(setting.Id, out string? value);
        string placeholder = setting.Secret ? (set ? "saved; leave empty to keep" : "not set") : string.Empty;
        string shown = setting.Secret ? string.Empty : value ?? setting.Default;
        Html reset = set ? Page.Check("Return to the default", "reset", setting.Id) : Html.Empty;
        return Html.Of($"""{Page.Field(setting.Name, $"setting.{setting.Id}", setting.Secret ? "password" : "text", shown, required: false, autocomplete: "new-password", placeholder: placeholder)}<div class="muted">{setting.Description}</div>{reset}""");
    }

    private Html State(AppRecord app, AppState state)
        => state switch
        {
            AppState.Running => Html.Of($"""<span class="good">Running</span>"""),
            AppState.Restarting => Html.Of($"""<span class="warn">Restarting</span>"""),
            AppState.Failed => Html.Of($"""<span class="bad">Failed</span>"""),
            _ => app.IsEnabled ? Html.Of($"""<span class="bad">Not running</span>""") : Html.Of($"""<span class="muted">Stopped</span>"""),
        };

    private async Task Act(HttpContext context, string id, Func<Task> action, string done)
    {
        await action();
        flash.Set(context, done);
        context.Response.Redirect($"/admin/apps/{id}");
    }

    private Task Check(HttpContext context, string id)
        => Act(context, id, () => manager.CheckForUpdate(id, context.RequestAborted), "Looked for a new release.");

    private async Task Update(HttpContext context, string id)
    {
        await sudo.Require(context);
        await manager.Update(id, context.RequestAborted);
        await Act(context, id, () => Task.CompletedTask, "Updated.");
    }

    private async Task SetSubdomain(HttpContext context, string id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        await manager.SetSubdomain(id, form["subdomain"].ToString(), context.RequestAborted);
        AppRecord app = (await apps.Find(id, context.RequestAborted))!;
        await Report(context, app, $"Moved to {config.Host(app.Subdomain)}.", false);
        context.Response.Redirect($"/admin/apps/{id}");
    }

    private async Task SetSender(HttpContext context, string id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        await Act(context, id, () => manager.SetSender(id, form["name"].ToString(), form["address"].ToString(), context.RequestAborted), "Saved.");
    }

    private async Task SaveSettings(HttpContext context, string id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        AppRecord app = await apps.Find(id, context.RequestAborted) ?? throw new PortalException("That app is not installed.");
        HashSet<string> reset = [.. form["reset"].ToArray().OfType<string>()];
        Dictionary<string, string?> values = [];
        foreach (ManifestSetting setting in app.Manifest.Settings)
        {
            string value = form[$"setting.{setting.Id}"].ToString();
            if (reset.Contains(setting.Id))
            {
                values[setting.Id] = null;
            }
            else if (form.ContainsKey($"setting.{setting.Id}") && !(setting.Secret && value.Length == 0))
            {
                // A value left at the default stays unsaved, so that a later release can change the default.
                values[setting.Id] = !setting.Secret && value == setting.Default ? null : value;
            }
        }

        await Act(context, id, () => manager.SaveSettings(id, values, context.RequestAborted), "Settings saved.");
    }

    private async Task Delete(HttpContext context, string id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        await sudo.Require(context);
        await manager.Delete(id, form.ContainsKey("purge"), context.RequestAborted);
        flash.Set(context, "Deleted.");
        context.Response.Redirect("/admin/apps");
    }

    // A subdomain the tunnel or DNS sends elsewhere is allowed, but worth saying.
    private async Task Report(HttpContext context, AppRecord app, string message, bool error)
    {
        bool reachable = await reachability.Reaches(config.Url(app.Subdomain), context.RequestAborted);
        flash.Set(context, reachable ? message : $"{message} Note: {config.Url(app.Subdomain)} did not reach this portal from here; check the tunnel and DNS.", error || !reachable);
    }
}
