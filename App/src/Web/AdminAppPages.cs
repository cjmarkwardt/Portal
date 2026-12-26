namespace Markwardt.Portal;

/// <summary>
/// The administrator's pages about apps.
/// </summary>
internal sealed class AdminAppPages(IAppStore apps, IAppManager manager, IReachability reachability, IWaitingUpdates waiting, IFlash flash, PortalConfig config) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/modules", List);
        endpoints.MapPost("/admin/modules", Add);
        endpoints.MapPost("/admin/modules/check", CheckAll);
        endpoints.MapPost("/admin/modules/install", Install);
        endpoints.MapGet("/admin/modules/{id}", (HttpContext context, string id) => Show(context, id));
        endpoints.MapPost("/admin/modules/{id}/start", (HttpContext context, string id) => Act(context, id, () => manager.Start(id), "Started."));
        endpoints.MapPost("/admin/modules/{id}/stop", (HttpContext context, string id) => Act(context, id, () => manager.Stop(id), "Stopped."));
        endpoints.MapPost("/admin/modules/{id}/restart", (HttpContext context, string id) => Act(context, id, () => manager.Start(id), "Restarted."));
        endpoints.MapPost("/admin/modules/{id}/check", Check);
        endpoints.MapPost("/admin/modules/{id}/update", Update);
        endpoints.MapPost("/admin/modules/{id}/cancel", Cancel);
        endpoints.MapPost("/admin/modules/{id}/subdomain", SetSubdomain);
        endpoints.MapPost("/admin/modules/{id}/sender", SetSender);
        endpoints.MapPost("/admin/modules/{id}/settings", SaveSettings);
        endpoints.MapPost("/admin/modules/{id}/delete", Delete);
    }

    private async Task List(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        List<Html> rows = [];
        foreach (AppRecord app in await apps.List(cancellation))
        {
            AppState state = manager.State(app.Id);
            Html update = app.HasUpdate
                ? Page.Form(context, $"/admin/modules/{app.Id}/update", Html.Of($"""<button>Update to {app.LatestVersion}</button>"""), inline: true)
                : app.PendingVersion is null
                    ? Html.Of($"""<span class="muted">Up to date</span>""")
                    : Html.Of($"""<span class="warn">{app.PendingVersion} waiting</span>""");
            Html error = app.Error is null ? Html.Empty : Html.Of($"""<div class="bad">{app.Error}</div>""");
            rows.Add(Html.Of($"""
                <tr><td><a href="/admin/modules/{app.Id}">{app.Manifest.Name}</a>{error}</td>
                <td data-label="Address"><a href="{config.Url(app.Subdomain)}/">{config.Host(app.Subdomain)}</a></td>
                <td data-label="State">{State(app, state)}</td><td data-label="Version">{app.Version}</td><td data-label="Update">{update}</td></tr>
                """));
        }

        Html table = rows.Count == 0
            ? Html.Of($"""<div class="card"><p>No modules.</p></div>""")
            : Html.Of($"""<div class="card"><table class="stack"><tr><th>Module</th><th>Address</th><th>State</th><th>Version</th><th>Update</th></tr>{rows}</table>{Page.Button(context, "/admin/modules/check", "Check for updates")}</div>""");
        Html add = Page.Form(context, "/admin/modules", Html.Of($"""
            {Page.Field("GitHub URL", "repository", placeholder: "https://github.com/owner/name")}
            {Page.Field("Subdomain", "subdomain")}
            <button>Add</button>
            """));
        await Page.Write(context, "Modules", Html.Of($"""{await waiting.Card(context)}{table}{await Available(context)}<div class="card"><h2>Add from GitHub</h2>{add}</div>"""));
    }

    private async Task Add(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        string id = await manager.Add(form["repository"].ToString(), form["subdomain"].ToString(), context.RequestAborted);
        await Installed(context, id);
    }

    // The modules of the portal's own release that are not installed, each with where it is to be served.
    private async Task<Html> Available(HttpContext context)
    {
        IReadOnlyList<BundledModule> available;
        try
        {
            available = await manager.Available(context.RequestAborted);
        }
        catch (PortalException exception)
        {
            return Html.Of($"""<div class="card"><h2>Available</h2><p class="bad">{exception.Message}</p></div>""");
        }

        return available.Count == 0
            ? Html.Empty
            : Html.Of($"""
                <div class="card"><h2>Available</h2>{available.Select(module => Page.Form(context, "/admin/modules/install", Html.Of($"""
                    <input type="hidden" name="id" value="{module.Id}"><div class="install"><span>{module.Name}</span><input type="text" name="subdomain" value="{module.Id}" aria-label="Subdomain of {module.Name}" required><button>Install</button></div>
                    """)))}</div>
                """);
    }

    private async Task Install(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        string id = form["id"].ToString();
        await manager.Install(id, form["subdomain"].ToString(), context.RequestAborted);
        await Installed(context, id);
    }

    private async Task Installed(HttpContext context, string id)
    {
        AppRecord app = (await apps.Find(id, context.RequestAborted))!;
        await Report(context, app, app.Error is null ? $"{app.Manifest.Name} {app.Version} installed." : $"{app.Manifest.Name} installed but did not start. {app.Error}", app.Error is not null);
        context.Response.Redirect($"/admin/modules/{id}");
    }

    private async Task CheckAll(HttpContext context)
    {
        await manager.CheckForUpdates(context.RequestAborted);
        flash.Set(context, "Checked for updates.");
        context.Response.Redirect("/admin/modules");
    }

    private async Task Show(HttpContext context, string id)
    {
        CancellationToken cancellation = context.RequestAborted;
        if (await apps.Find(id, cancellation) is not { } app)
        {
            await Page.Message(context, StatusCodes.Status404NotFound, "No such module", "It is not installed.", ("/admin/modules", "All modules"));
            return;
        }

        string route = $"/admin/modules/{app.Id}";
        AppState state = manager.State(app.Id);
        IReadOnlyDictionary<string, string> saved = await apps.Settings(app.Id, cancellation);
        Html error = app.Error is null ? Html.Empty : Html.Of($"""<p class="bad">{app.Error}</p>""");
        Html update = app.HasUpdate
            ? Page.Form(context, $"{route}/update", Html.Of($"""<button>Update to {app.LatestVersion}</button>"""))
            : app.IsBundled ? Html.Empty : Page.Button(context, $"{route}/check", "Check for updates");
        Html source = app.IsBundled
            ? Html.Of($"""<span class="muted">Comes with the portal</span>""")
            : Html.Of($"""<a href="https://github.com/{app.Repository}">github.com/{app.Repository}</a>""");
        Html run = app.IsEnabled
            ? Html.Of($"""{Page.Button(context, $"{route}/restart", "Restart")}{Page.Button(context, $"{route}/stop", "Stop")}""")
            : Page.Button(context, $"{route}/start", "Start");

        Html settings = app.Manifest.Settings.Count == 0 ? Html.Empty : Html.Of($"""
            <div class="card"><h2>Settings</h2>{Page.Form(context, $"{route}/settings", Html.Of($"""{app.Manifest.Settings.Select(setting => Setting(setting, saved))}<button>Save and restart</button>"""))}</div>
            """);
        Html permissions = app.Manifest.Permissions.Count == 0
            ? Html.Of($"""<p class="muted">Access only.</p>""")
            : Html.Of($"""<ul>{app.Manifest.Permissions.Select(permission => Html.Of($"""<li>{permission.Name} <span class="muted">{permission.Description}</span></li>"""))}</ul>""");

        Html body = Html.Of($"""
            {await waiting.Card(context)}<div class="card"><p>{app.Manifest.Description}</p>
            <p>{State(app, state)} · version {app.Version} · library {app.LibraryVersion ?? "unknown"}<br>
            <a href="{config.Url(app.Subdomain)}/">{config.Url(app.Subdomain)}</a><br>{source}</p>
            {error}{run}{update}</div>
            <div class="columns">{settings}
            <div class="card">{Page.Form(context, $"{route}/subdomain", Html.Of($"""{Page.Field("Subdomain", "subdomain", value: app.Subdomain)}<button>Save</button>"""))}</div>
            <div class="card"><h2>Mail sender</h2>{Page.Form(context, $"{route}/sender", Html.Of($"""
                {Page.Field("Name", "name", value: app.SenderName ?? string.Empty, required: false, placeholder: app.Manifest.Name)}
                {Page.Field("Address", "address", "email", app.SenderAddress ?? string.Empty, required: false, placeholder: "Default")}
                <button>Save</button>
                """))}</div>
            <div class="card"><h2>Permissions</h2>{permissions}<p><a href="/admin/roles">Edit roles</a></p></div></div>
            <div class="card"><h2>Log</h2><pre>{await manager.Log(app.Id, cancellation)}</pre></div>
            <div class="card">{Page.Form(context, $"{route}/delete", Html.Of($"""
                {Page.Check("Delete data too", "purge")}
                <button class="danger">Uninstall</button>
                """))}</div>
            """);
        await Page.Write(context, app.Manifest.Name, body);
    }

    private Html Setting(ManifestSetting setting, IReadOnlyDictionary<string, string> saved)
    {
        bool set = saved.TryGetValue(setting.Id, out string? value);
        string placeholder = setting.Secret ? (set ? "Unchanged" : "Not set") : string.Empty;
        string shown = setting.Secret ? string.Empty : value ?? setting.Default;
        Html reset = set ? Page.Check("Reset to default", "reset", setting.Id) : Html.Empty;
        return Html.Of($"""{Page.Field(setting.Name, $"setting.{setting.Id}", setting.Secret ? "password" : "text", shown, required: false, autocomplete: "new-password", placeholder: placeholder)}<div class="muted">{setting.Description}</div>{reset}""");
    }

    private Html State(AppRecord app, AppState state)
        => state switch
        {
            AppState.Running => Html.Of($"""<span class="good">Running</span>"""),
            AppState.Failed => Html.Of($"""<span class="bad">Failed</span>"""),
            _ => app.IsEnabled ? Html.Of($"""<span class="bad">Not running</span>""") : Html.Of($"""<span class="muted">Stopped</span>"""),
        };

    private async Task Act(HttpContext context, string id, Func<Task> action, string done)
    {
        await action();
        flash.Set(context, done);
        context.Response.Redirect($"/admin/modules/{id}");
    }

    private Task Check(HttpContext context, string id)
        => Act(context, id, () => manager.CheckForUpdate(id, context.RequestAborted), "Checked for updates.");

    private async Task Update(HttpContext context, string id)
    {
        await manager.Queue(id, context.RequestAborted);
        flash.Set(context, "Queued. Restart to apply.");
        Back(context, $"/admin/modules/{id}");
    }

    private async Task Cancel(HttpContext context, string id)
    {
        await manager.Cancel(id, context.RequestAborted);
        flash.Set(context, "Cancelled.");
        Back(context, $"/admin/modules/{id}");
    }

    // To the page the button was on, which may be the list, an app or the system page.
    private void Back(HttpContext context, string otherwise)
        => context.Response.Redirect(Uri.TryCreate(context.Request.Headers.Referer.ToString(), UriKind.Absolute, out Uri? from) ? LocalPath.Of(from.PathAndQuery) : otherwise);

    private async Task SetSubdomain(HttpContext context, string id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        await manager.SetSubdomain(id, form["subdomain"].ToString(), context.RequestAborted);
        AppRecord app = (await apps.Find(id, context.RequestAborted))!;
        await Report(context, app, $"Moved to {config.Host(app.Subdomain)}.", false);
        context.Response.Redirect($"/admin/modules/{id}");
    }

    private async Task SetSender(HttpContext context, string id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        await Act(context, id, () => manager.SetSender(id, form["name"].ToString(), form["address"].ToString(), context.RequestAborted), "Saved.");
    }

    private async Task SaveSettings(HttpContext context, string id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        AppRecord app = await apps.Find(id, context.RequestAborted) ?? throw new PortalException("That module is not installed.");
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

        await Act(context, id, () => manager.SaveSettings(id, values, context.RequestAborted), "Saved.");
    }

    private async Task Delete(HttpContext context, string id)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        await manager.Delete(id, form.ContainsKey("purge"), context.RequestAborted);
        flash.Set(context, "Uninstalled.");
        context.Response.Redirect("/admin/modules");
    }

    // A subdomain the tunnel or DNS sends elsewhere is allowed, but worth saying.
    private async Task Report(HttpContext context, AppRecord app, string message, bool error)
    {
        bool reachable = await reachability.Reaches(config.Url(app.Subdomain), context.RequestAborted);
        flash.Set(context, reachable ? message : $"{message} {config.Url(app.Subdomain)} does not reach this portal; check the tunnel and DNS.", error || !reachable);
    }
}
