namespace Markwardt.Portal.Sample;

/// <summary>
/// A small module using each thing the portal offers.
/// </summary>
internal sealed class SampleModule : IPortalModule
{
    /// <inheritdoc />
    public void Add(WebApplicationBuilder builder)
    {
        builder.Services.AddRazorComponents();
        builder.Services.AddSingleton<IVisits, Visits>();
        builder.Services.AddSingleton(TimeProvider.System);
    }

    /// <inheritdoc />
    public void Use(WebApplication app)
    {
        // The web app of the Client folder: its files, and its page for every address nothing below answers.
        app.MapPortalClient();
        app.UseWebSockets();

        app.MapGet("/api/home", Home);
        app.MapPost("/api/invites", async (IPortal portal, TimeProvider time, CancellationToken cancellation) =>
            Results.Json((await portal.Invites.Create(new PortalInviteOptions { Uses = 1, Expires = time.GetUtcNow().AddDays(1), AllowsSignUp = true }, cancellation)).Url))
            .RequirePermission("invite");
        app.MapGet("/api/invites", async (IPortal portal, CancellationToken cancellation) => Results.Json(await portal.Invites.List(cancellation))).RequirePermission("invite");
        app.MapDelete("/api/invites/{id}", async (IPortal portal, string id, CancellationToken cancellation) =>
        {
            await portal.Invites.Revoke(id, cancellation);
            return Results.Ok();
        }).RequirePermission("invite");
        app.MapGet("/open", (HttpContext context) => SamplePage.Of(context, "Open to anyone", $"<p>Visitor: {(context.PortalUser is null ? "anonymous" : "signed in")}</p>"));
        app.MapGet("/reports", (HttpContext context) => SamplePage.Of(context, "Reports", "<p>Only for those allowed to see reports.</p>")).RequirePermission("reports");
        app.MapGet("/component", () => new RazorComponentResult<SampleComponent>());
        app.MapGet("/users", async (IPortal portal, CancellationToken cancellation) => Results.Json(await portal.Users.List(cancellation))).RequirePermission("reports");
        app.MapGet("/users/{id}", async (IPortal portal, string id, CancellationToken cancellation) =>
            await portal.Users.Get(id, cancellation) is { } user ? Results.Json(user) : Results.NotFound()).RequirePermission("reports");
        app.MapGet("/about", async (IPortal portal, CancellationToken cancellation) => Results.Json(await portal.App(cancellation)));
        app.MapGet("/request", (HttpContext context) => Results.Json(new
        {
            context.Request.Scheme,
            Host = context.Request.Host.Value,
            Client = context.Connection.RemoteIpAddress?.ToString(),
            Cookie = context.Request.Headers.Cookie.ToString(),
            Forwarded = context.Request.Headers["X-Forwarded-For"].ToString(),
        }));
        app.MapGet("/cookie", (HttpContext context) =>
        {
            context.Response.Cookies.Append("theme", "dark", new CookieOptions { Domain = context.Request.Host.Host });
            context.Response.Cookies.Append("portal_session", "forged");
            return Results.Ok();
        });
        app.MapPost("/mail", Mail);
        app.MapPost("/visit", async (IVisits visits, CancellationToken cancellation) => Results.Text((await visits.Add(cancellation)).ToString(CultureInfo.InvariantCulture)));
        app.Map("/socket", Echo);
    }

    private IResult Home(HttpContext context, IConfiguration configuration, PortalUser? user)
        => Results.Json(new
        {
            Greeting = configuration["Settings:greeting"] ?? string.Empty,
            user?.Email,
            HasKey = !string.IsNullOrEmpty(configuration["Settings:api-key"]),
            CanReport = user?.Can("reports") == true,
            context.PortalIdentity?.PortalUrl,
            Apps = (context.PortalIdentity?.Apps ?? []).Select(app => new { Text = app.Name, app.Url }),
        });

    private async Task<IResult> Mail(HttpContext context, IPortal portal, PortalUser? user, CancellationToken cancellation)
    {
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await portal.Mail.Send(user.Email, "Hello from Sample", "This message was sent through the portal.", cancellation);
        return SamplePage.Of(context, "Mail", "<p>Queued.</p>");
    }

    private async Task Echo(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
        byte[] buffer = new byte[4096];
        while (true)
        {
            WebSocketReceiveResult received = await socket.ReceiveAsync(buffer, context.RequestAborted);
            if (received.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, context.RequestAborted);
                return;
            }

            await socket.SendAsync(buffer.AsMemory(0, received.Count), received.MessageType, received.EndOfMessage, context.RequestAborted);
        }
    }
}
