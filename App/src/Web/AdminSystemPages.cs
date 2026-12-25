namespace Markwardt.Portal;

/// <summary>
/// The administrator's page about the portal itself: its version and updates, local administration and the GitHub token.
/// </summary>
internal sealed class AdminSystemPages(
    IPortalUpdater updater,
    IAccountService accounts,
    ISettingsStore settings,
    IFlash flash,
    PortalInstance instance,
    IHostApplicationLifetime lifetime,
    PortalConfig config) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/system", Show);
        endpoints.MapPost("/admin/system/check", Check);
        endpoints.MapPost("/admin/system/update", Update);
        endpoints.MapPost("/admin/system/token", SetToken);
        endpoints.MapPost("/admin/system/local/on", (HttpContext context) => SetLocalAdmin(context, true));
        endpoints.MapPost("/admin/system/local/off", (HttpContext context) => SetLocalAdmin(context, false));
    }

    private async Task Show(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        string? latest = await updater.Latest(cancellation);
        bool newer = ReleaseVersion.IsNewer(latest, updater.Version);
        Html update = !updater.CanUpdate
            ? Html.Of($"""<p class="muted">This portal does not run from an installed release, so it cannot update itself.</p>""")
            : newer
                ? Page.Form(context, "/admin/system/update", Html.Of($"""<button>Update to {latest}</button>"""))
                : Html.Of($"""<p class="muted">{(latest is null ? "No release has been seen yet." : "This is the newest release.")}</p>""");
        Html failure = await updater.Failure(cancellation) is { } problem ? Html.Of($"""<p class="bad">{problem}</p>""") : Html.Empty;
        bool saved = await settings.Get(ReleaseSource.TokenSetting, cancellation) is not null;
        Html token = Page.Form(context, "/admin/system/token", Html.Of($"""
            {Page.Field("GitHub access token", "token", "password", required: false, autocomplete: "new-password", placeholder: saved ? "saved; leave empty to keep" : "not set")}
            {(saved ? Page.Check("Remove the saved token", "remove") : Html.Empty)}
            <button>Save</button>
            """));
        Html local = await accounts.IsLocalAdminEnabled(cancellation)
            ? Html.Of($"""<p class="muted">On: anyone using this computer can administer the portal at {config.LocalUrl} without signing in.</p>{Page.Button(context, "/admin/system/local/off", "Turn off local admin")}""")
            : Html.Of($"""<p class="muted">Off: only administrator accounts can administer the portal.</p>{Page.Button(context, "/admin/system/local/on", "Turn on local admin")}""");
        await Page.Write(context, "System", Html.Of($"""
            <div class="card"><h2>Portal</h2><p>Version {updater.Version} · updates from {config.UpdateRepository}</p>{failure}{update}{Page.Button(context, "/admin/system/check", "Check for updates")}</div>
            <div class="card"><h2>Local admin</h2>{local}</div>
            <div class="card"><h2>GitHub</h2><p class="muted">Needed for private repositories, and it raises the rate limit for public ones. A read-only token for the repositories in use is enough.</p>{token}</div>
            """));
    }

    private async Task Check(HttpContext context)
    {
        await updater.Check(context.RequestAborted);
        flash.Set(context, "Looked for a new release of the portal.");
        context.Response.Redirect("/admin/system");
    }

    private async Task Update(HttpContext context)
    {
        await updater.Stage(context.RequestAborted);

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
            lifetime.StopApplication();
            return Task.CompletedTask;
        });
        await Page.Write(context, "Updating", Html.Of($"""<div class="card"><p>The new version is downloaded. The portal is restarting; this page follows it. Apps keep running.</p><p><a href="/admin/system">Look now</a></p></div>{script}"""));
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
