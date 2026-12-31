namespace Markwardt.Portal.OpenFixture;

/// <summary>
/// An open module with a worker: it tells who it sees, asks its worker and makes invites.
/// </summary>
internal sealed class OpenModule : IPortalModule
{
    /// <summary>Gets the module's identifier.</summary>
    internal const string Key = "open";

    /// <inheritdoc />
    public PortalManifest Manifest { get; } = new()
    {
        Id = Key,
        Name = "Open",
        Open = true,
        Worker = "OpenFixture.Worker.dll",
        Permissions = [new() { Id = "manage", Name = "Manage" }],
    };

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/", (HttpContext context) => context.PortalUser?.Email ?? "visitor");
        app.MapGet("/who", (HttpContext context) => Results.Json(new
        {
            context.PortalUser?.Email,
            context.PortalUser?.Name,
            context.PortalUser?.IsVerified,
            Permissions = context.PortalUser?.Permissions ?? [],
        }));
        app.MapGet("/worker", Ask);
        app.MapPost("/invites", async ([FromKeyedServices(Key)] IPortal portal, PortalInviteOptions options, CancellationToken cancellation) => Results.Json(await portal.Invites.Create(options, cancellation))).RequirePermission("manage");
        app.MapGet("/invites", async ([FromKeyedServices(Key)] IPortal portal, CancellationToken cancellation) => Results.Json(await portal.Invites.List(cancellation))).RequirePermission("manage");
        app.MapDelete("/invites/{id}", async ([FromKeyedServices(Key)] IPortal portal, string id, CancellationToken cancellation) =>
        {
            await portal.Invites.Revoke(id, cancellation);
            return Results.Ok();
        }).RequirePermission("manage");
    }

    private async Task<IResult> Ask([FromKeyedServices(Key)] IPortal portal, CancellationToken cancellation)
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
