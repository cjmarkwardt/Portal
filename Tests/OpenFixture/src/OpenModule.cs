namespace Markwardt.Portal.OpenFixture;

/// <summary>
/// An open module with a worker: it tells who it sees, asks its worker, makes invites and serves releases.
/// </summary>
internal sealed class OpenModule : IPortalModule
{
    /// <inheritdoc />
    public void Use(WebApplication app)
    {
        app.MapGet("/", (HttpContext context) => context.PortalUser?.Email ?? "visitor");
        app.MapGet("/who", (HttpContext context) => Results.Json(new
        {
            context.PortalUser?.Email,
            context.PortalUser?.Name,
            context.PortalUser?.IsVerified,
            Permissions = context.PortalUser?.Permissions ?? [],
            Apps = (context.PortalIdentity?.Apps ?? []).Select(other => other.Name),
        }));
        app.MapGet("/worker", Ask);
        app.MapPost("/invites", async (IPortal portal, PortalInviteOptions options, CancellationToken cancellation) => Results.Json(await portal.Invites.Create(options, cancellation))).RequirePermission("manage");
        app.MapGet("/invites", async (IPortal portal, CancellationToken cancellation) => Results.Json(await portal.Invites.List(cancellation))).RequirePermission("manage");
        app.MapDelete("/invites/{id}", async (IPortal portal, string id, CancellationToken cancellation) =>
        {
            await portal.Invites.Revoke(id, cancellation);
            return Results.Ok();
        }).RequirePermission("manage");

        // A release API such as one a module serves to the portal it runs in, with the token it asks for.
        app.MapGet("/api/releases/{suite}/{product}/latest", (HttpContext context, IPortal portal) =>
        {
            if (context.Request.Headers.Authorization != "Bearer open-sesame")
            {
                return Results.Unauthorized();
            }

            string file = Path.Combine(portal.DataFolder, "latest.json");
            return File.Exists(file) ? Results.Text(File.ReadAllText(file), "application/json") : Results.NotFound();
        });
        app.MapGet("/files/{name}", (HttpContext context, IPortal portal, string name) =>
            context.Request.Headers.Authorization == "Bearer open-sesame" ? Results.File(Path.Combine(portal.DataFolder, Path.GetFileName(name))) : Results.Unauthorized());
    }

    private async Task<IResult> Ask(IPortal portal, CancellationToken cancellation)
    {
        using HttpClient client = new(new SocketsHttpHandler
        {
            ConnectCallback = async (_, limit) =>
            {
                Socket socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                await socket.ConnectAsync(new UnixDomainSocketEndPoint(portal.WorkerSocket!), limit);
                return new NetworkStream(socket, ownsSocket: true);
            },
        });
        try
        {
            return Results.Text(await client.GetStringAsync("http://worker/", cancellation), "application/json");
        }
        catch (HttpRequestException)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }
}
