namespace Markwardt.Portal;

/// <summary>
/// The administrator's page about the portal itself: its version and updates, local administration and the GitHub token.
/// </summary>
internal sealed class AdminSystemPages(
    IPortalUpdater updater,
    IAppManager apps,
    IAccountService accounts,
    ISettingsStore settings,
    IWaitingUpdates waiting,
    IRestart restart,
    IFlash flash,
    PortalInstance instance,
    PortalConfig config) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/system", Show);
        endpoints.MapPost("/admin/system/check", Check);
        endpoints.MapPost("/admin/system/update", Update);
        endpoints.MapPost("/admin/system/cancel", Cancel);
        endpoints.MapPost("/admin/system/restart", RestartPortal);
        endpoints.MapPost("/admin/system/token", SetToken);
        endpoints.MapPost("/admin/system/local/on", (HttpContext context) => SetLocalAdmin(context, true));
        endpoints.MapPost("/admin/system/local/off", (HttpContext context) => SetLocalAdmin(context, false));
    }

    private async Task Show(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        string? latest = await updater.Latest(cancellation);
        bool newer = ReleaseVersion.IsNewer(latest, updater.Version) && latest != updater.Queued;
        Html update = !updater.CanUpdate
            ? Html.Of($"""<p class="muted">Updates need an installed release.</p>""")
            : newer
                ? Page.Form(context, "/admin/system/update", Html.Of($"""<button>Update to {latest}</button>"""))
                : updater.Queued is { } queued
                    ? Html.Of($"""<p class="warn">{queued} waiting</p>""")
                    : Html.Of($"""<p class="muted">{(latest is null ? "No release found." : "Up to date.")}</p>""");
        Html failure = await updater.Failure(cancellation) is { } problem ? Html.Of($"""<p class="bad">{problem}</p>""") : Html.Empty;
        bool saved = await settings.Get(ReleaseSource.TokenSetting, cancellation) is not null;
        Html token = Page.Form(context, "/admin/system/token", Html.Of($"""
            {Page.Field("Access token", "token", "password", required: false, autocomplete: "new-password", placeholder: saved ? "Unchanged" : "Not set")}
            {(saved ? Page.Check("Remove token", "remove") : Html.Empty)}
            <button>Save</button>
            """));
        Html local = await accounts.IsLocalAdminEnabled(cancellation)
            ? Html.Of($"""<p class="muted">On at {config.LocalUrl}, no sign-in.</p>{Page.Button(context, "/admin/system/local/off", "Turn off")}""")
            : Html.Of($"""<p class="muted">Off.</p>{Page.Button(context, "/admin/system/local/on", "Turn on")}""");
        await Page.Write(context, "System", Html.Of($"""
            {await waiting.Card(context)}<div class="columns"><div class="card"><h2>Portal</h2><p>Version {updater.Version}</p>{failure}{update}{Page.Button(context, "/admin/system/check", "Check for updates")}{Page.Button(context, "/admin/system/restart", "Restart portal")}</div>
            <div class="card"><h2>Local admin</h2>{local}</div>
            <div class="card"><h2>GitHub</h2>{token}</div></div>
            """));
    }

    private async Task Update(HttpContext context)
    {
        IReadOnlyList<string> unqueued = await apps.UpdatePortal(context.RequestAborted);
        List<string> problems = [.. unqueued, .. await Problems(context)];
        flash.Set(context, problems.Count == 0 ? "Queued. Restart to apply." : $"Queued, with problems. {string.Join(" ", problems.Distinct())}", problems.Count > 0);
        context.Response.Redirect("/admin/system");
    }

    private async Task Cancel(HttpContext context)
    {
        await apps.CancelPortal(context.RequestAborted);
        flash.Set(context, "Cancelled.");
        context.Response.Redirect("/admin/system");
    }

    private async Task RestartPortal(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        if (!form.ContainsKey("anyway") && await Problems(context) is { Count: > 0 } problems)
        {
            // What does not load goes back to its old version after a restart, so it is still the administrator's call.
            await Page.Write(context, "Not restarted", Html.Of($"""
                <div class="card"><ul>{problems.Select(problem => Html.Of($"""<li class="bad">{problem}</li>"""))}</ul>
                {Page.Form(context, "/admin/system/restart", Html.Of($"""<input type="hidden" name="anyway" value="on"><button class="danger">Restart anyway</button>"""))}
                <p><a href="/admin/system">Back</a></p></div>
                """));
            return;
        }

        string nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        context.Response.Headers.ContentSecurityPolicy = $"default-src 'none'; style-src 'unsafe-inline'; script-src 'nonce-{nonce}'; connect-src 'self'; base-uri 'none'; frame-ancestors 'none'";
        Html script = Html.Trusted($$"""
            <script nonce="{{HtmlEncoder.Default.Encode(nonce)}}">
            setInterval(async () => {
              try {
                const answer = await fetch('{{Reachability.PingPath}}', { cache: 'no-store' });
                if (answer.ok && (await answer.json()).instance !== '{{instance.Id}}') { location.href = '/admin/system'; }
              } catch { }
            }, 2000);
            </script>
            """);
        context.Response.OnCompleted(() =>
        {
            restart.Request();
            return Task.CompletedTask;
        });
        await Page.Write(context, "Restarting", Html.Of($"""<div class="card"><p>Restarting...</p><p><a href="/admin/system">Reload</a></p></div>{script}"""));
    }

    private async Task<IReadOnlyList<string>> Problems(HttpContext context)
    {
        try
        {
            return await apps.Verify(context.RequestAborted);
        }
        catch (PortalException exception)
        {
            return [exception.Message];
        }
    }

    private async Task Check(HttpContext context)
    {
        await updater.Check(context.RequestAborted);
        flash.Set(context, "Checked for updates.");
        context.Response.Redirect("/admin/system");
    }

    private async Task SetLocalAdmin(HttpContext context, bool enabled)
    {
        await accounts.SetLocalAdmin(enabled, context.RequestAborted);
        flash.Set(context, enabled ? "Local admin is on." : "Local admin is off.");
        context.Response.Redirect("/admin/system");
    }

    private async Task SetToken(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        string token = form["token"].ToString().Trim();
        if (form.ContainsKey("remove"))
        {
            await settings.Set(ReleaseSource.TokenSetting, null, context.RequestAborted);
        }
        else if (token.Length > 0)
        {
            await settings.Set(ReleaseSource.TokenSetting, token.All(character => char.IsAsciiLetterOrDigit(character) || character == '_') ? token : throw new PortalException("That does not look like a token."), context.RequestAborted);
        }

        flash.Set(context, "Saved.");
        context.Response.Redirect("/admin/system");
    }
}
