namespace Markwardt.Portal.Sample;

/// <summary>
/// A small app using each thing the portal offers.
/// </summary>
internal static class Program
{
    private static readonly SemaphoreSlim counting = new(1, 1);

    /// <summary>Runs the app.</summary>
    public static async Task Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.AddPortal();

        WebApplication app = builder.Build();
        app.UsePortal();
        app.UseWebSockets();

        app.MapGet("/", Home);
        app.MapGet("/open", (HttpContext context) => SamplePage.Of(context, "Open to anyone", $"<p>Visitor: {(context.PortalUser is null ? "anonymous" : "signed in")}</p>"));
        app.MapGet("/reports", (HttpContext context) => SamplePage.Of(context, "Reports", "<p>Only for those allowed to see reports.</p>")).RequirePermission("reports");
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
            Forged = context.Request.Headers["X-Portal-Forged"].ToString(),
        }));
        app.MapPost("/mail", Mail);
        app.MapPost("/visit", async (IPortal portal, CancellationToken cancellation) => Results.Text((await Visit(portal, cancellation)).ToString()));
        app.Map("/socket", Echo);

        await app.RunAsync();
    }

    private static IResult Home(HttpContext context, IConfiguration configuration, PortalUser? user)
    {
        HtmlEncoder encoder = HtmlEncoder.Default;
        string reports = user?.Can("reports") == true ? "<p><a href=\"/reports\">Reports</a></p>" : string.Empty;
        return SamplePage.Of(context, "Sample", $"""
            <p>{encoder.Encode(configuration["Settings:greeting"] ?? "")}, {encoder.Encode(user?.Email ?? "visitor")}.</p>
            <p>API key: {(string.IsNullOrEmpty(configuration["Settings:api-key"]) ? "not set" : "set")}</p>
            {reports}
            <form method="post" action="/mail"><button>Mail me</button></form>
            <p><a href="/open">A page anyone can open</a></p>
            """);
    }

    private static async Task<IResult> Mail(HttpContext context, IPortal portal, PortalUser? user, CancellationToken cancellation)
    {
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await portal.Mail.Send(user.Email, "Hello from Sample", "This message was sent through the portal.", cancellation);
        return SamplePage.Of(context, "Mail", "<p>Queued.</p>");
    }

    private static async Task<int> Visit(IPortal portal, CancellationToken cancellation)
    {
        await counting.WaitAsync(cancellation);
        try
        {
            string file = Path.Combine(portal.DataFolder, "visits.txt");
            int visits = File.Exists(file) ? int.Parse(await File.ReadAllTextAsync(file, cancellation)) + 1 : 1;
            await File.WriteAllTextAsync(file, visits.ToString(), cancellation);
            return visits;
        }
        finally
        {
            counting.Release();
        }
    }

    private static async Task Echo(HttpContext context)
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
