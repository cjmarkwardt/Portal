using Markwardt.Portal.Modules;
using System.Text.Encodings.Web;

/// <summary>
/// The app: its services, middleware and pages.
/// </summary>
internal sealed class AppModule : IPortalModule
{
    /// <inheritdoc />
    public void Use(WebApplication app)
        => app.MapGet("/", (HttpContext context, PortalUser user) => Results.Content(
            $"""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>PortalApp</title></head>
            <body style="margin:0;font-family:system-ui,sans-serif">
            {PortalHeader.Render(context)}
            <main style="padding:1rem"><h1>PortalApp</h1><p>Hello, {HtmlEncoder.Default.Encode(user.Email)}.</p></main>
            </body></html>
            """,
            "text/html; charset=utf-8"));
}
