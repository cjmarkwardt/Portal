namespace Markwardt.Portal;

/// <summary>
/// The administrator's page about mail: the server, a test and what was sent.
/// </summary>
internal sealed class AdminMailPages(IMailService mail, IAppStore apps, IFlash flash) : IPages
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/mail", Show);
        endpoints.MapPost("/admin/mail", Save);
        endpoints.MapPost("/admin/mail/test", Test);
        endpoints.MapPost("/admin/mail/{id:long}/retry", Retry);
    }

    private async Task Show(HttpContext context)
    {
        CancellationToken cancellation = context.RequestAborted;
        MailSettings? saved = await mail.Settings(cancellation);
        MailSettings settings = saved ?? new MailSettings();
        Html security = Html.Join(((string[])["starttls", "ssl", "auto", "none"]).Select(value =>
            Html.Of($"""<option value="{value}" {(value == settings.Security ? Html.Of($"selected") : Html.Empty)}>{value}</option>""")));
        Html form = Page.Form(context, "/admin/mail", Html.Of($"""
            {Page.Field("SMTP server", "host", value: settings.Host)}
            {Page.Field("Port", "port", "number", settings.Port.ToString(CultureInfo.InvariantCulture))}
            <label for="security">Encryption</label><select id="security" name="security">{security}</select>
            {Page.Field("User", "user", value: settings.User, required: false)}
            {Page.Field("Password or API key", "password", "password", required: false, autocomplete: "new-password", placeholder: settings.Password.Length > 0 ? "saved; leave empty to keep" : "")}
            {Page.Field("Sender address", "from", "email", settings.FromAddress)}
            {Page.Field("Sender name of the portal's own mail", "fromName", value: settings.FromName)}
            <button>Save</button>
            """));
        Html test = saved is null ? Html.Empty : Html.Of($"""
            <div class="card"><h2>Test</h2>{Page.Form(context, "/admin/mail/test", Html.Of($"""{Page.Field("Send a test message to", "to", "email", Viewer.Of(context)!.User?.Email ?? string.Empty)}<button>Send test email</button>"""))}</div>
            """);

        Dictionary<string, string> names = (await apps.List(cancellation)).ToDictionary(app => app.Id, app => app.Manifest.Name);
        List<Html> rows = [.. (await mail.Recent(cancellation)).Select(entry => Html.Of($"""
            <tr><td>{entry.Created.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC</td>
            <td>{(entry.Mail.AppId is null ? "Portal" : names.GetValueOrDefault(entry.Mail.AppId, entry.Mail.AppId))}</td>
            <td>{entry.Mail.To}<div class="muted">{entry.Mail.Subject}</div></td>
            <td><span class="{(entry.Status == "sent" ? "good" : entry.Status == "failed" ? "bad" : "warn")}">{entry.Status}</span><div class="muted">{entry.Error}</div>
            {(entry.Status == "failed" ? Page.Button(context, $"/admin/mail/{entry.Id}/retry", "Retry") : Html.Empty)}</td></tr>
            """))];
        Html recent = rows.Count == 0
            ? Html.Of($"""<p class="muted">Nothing has been sent.</p>""")
            : Html.Of($"""<table><tr><th>Queued</th><th>From</th><th>To</th><th>State</th></tr>{rows}</table>""");
        await Page.Write(context, "Mail", Html.Of($"""<div class="card"><h2>Server</h2>{form}</div>{test}<div class="card"><h2>Recent messages</h2>{recent}</div>"""));
    }

    private async Task Save(HttpContext context)
    {
        IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted);
        MailSettings? saved = await mail.Settings(context.RequestAborted);
        string password = form["password"].ToString();
        await mail.SaveSettings(
            new MailSettings
            {
                Host = form["host"].ToString().Trim(),
                Port = int.TryParse(form["port"], CultureInfo.InvariantCulture, out int port) ? port : 0,
                Security = form["security"].ToString(),
                User = form["user"].ToString().Trim(),
                // A saved key is only reused for the same server, so that it cannot be sent to another one by editing the host.
                Password = password.Length > 0 ? password : saved is not null && saved.Host == form["host"].ToString().Trim() ? saved.Password : string.Empty,
                FromAddress = form["from"].ToString().Trim(),
                FromName = form["fromName"].ToString().Trim(),
            },
            context.RequestAborted);
        flash.Set(context, "Mail settings saved.");
        context.Response.Redirect("/admin/mail");
    }

    private async Task Test(HttpContext context)
    {
        await mail.Test((await context.Request.ReadFormAsync(context.RequestAborted))["to"].ToString(), context.RequestAborted);
        flash.Set(context, "The test message was handed to the server.");
        context.Response.Redirect("/admin/mail");
    }

    private async Task Retry(HttpContext context, long id)
    {
        await mail.Retry(id, context.RequestAborted);
        context.Response.Redirect("/admin/mail");
    }
}
