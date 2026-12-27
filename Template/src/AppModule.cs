/// <summary>
/// The app: its services, middleware and endpoints.
/// </summary>
internal sealed class AppModule : IPortalModule
{
    /// <inheritdoc />
    public void Use(WebApplication app)
    {
        // The web app of the Client folder: its files, and its page for every address nothing below answers.
        app.MapPortalClient();

        app.MapGet("/api/home", (HttpContext context, PortalUser user) => Results.Json(new
        {
            user.Email,
            context.PortalIdentity?.PortalUrl,
            Apps = (context.PortalIdentity?.Apps ?? []).Select(other => new { Text = other.Name, other.Url }),
        }));
    }
}
