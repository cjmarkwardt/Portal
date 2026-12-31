namespace Markwardt.Portal.Fixture;

/// <summary>
/// A module that does what tests ask a module to do, and misbehaves as its <c>behavior</c> setting says: it fails to
/// <c>load</c> or to <c>start</c>.
/// </summary>
internal sealed class FixtureModule : IPortalModule
{
    /// <inheritdoc />
    public void Add(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<IPortalModuleHooks, Hooks>();
        builder.Services.AddHostedService<StartNote>();
        if (builder.Configuration["Settings:behavior"] == "start")
        {
            builder.Services.AddHostedService<FailingService>();
        }
    }

    /// <inheritdoc />
    public void Use(WebApplication app)
    {
        if (app.Configuration["Settings:behavior"] == "load")
        {
            throw new InvalidOperationException("The fixture was told not to load.");
        }

        app.UseWebSockets();
        app.MapGet("/", (IConfiguration configuration) => configuration["Settings:word"]);
        app.MapGet("/throw", string () => throw new InvalidOperationException("The fixture was asked to throw."));
        app.MapGet("/open", (HttpContext context) => context.PortalUser?.Email ?? "anonymous");
        app.MapGet("/reports", () => "reports").RequirePermission("reports");
        app.MapGet("/who", (HttpContext context) => Results.Json(new
        {
            context.PortalUser?.Email,
            Permissions = context.PortalUser?.Permissions ?? [],
            context.PortalIdentity?.PortalUrl,
            context.PortalIdentity?.AppUrl,
            Apps = (context.PortalIdentity?.Apps ?? []).Select(other => other.Name),
        }));
        app.MapGet("/request", (HttpContext context) => Results.Json(new
        {
            Forwarded = context.Request.Headers["X-Forwarded-For"].ToString(),
            Client = context.Connection.RemoteIpAddress?.ToString(),
            Cookie = context.Request.Headers.Cookie.ToString(),
        }));
        app.MapGet("/cookie", (HttpContext context) =>
        {
            context.Response.Cookies.Append("theme", "dark", new CookieOptions { Domain = "portal.test" });
            context.Response.Cookies.Append("portal_session", "taken over");
            return "set";
        });
        app.MapPost("/visit", async (IPortal portal, CancellationToken cancellation) =>
        {
            string file = Path.Combine(portal.DataFolder, "visits");
            int visits = File.Exists(file) ? int.Parse(await File.ReadAllTextAsync(file, cancellation), CultureInfo.InvariantCulture) : 0;
            await File.WriteAllTextAsync(file, (++visits).ToString(CultureInfo.InvariantCulture), cancellation);
            return visits.ToString(CultureInfo.InvariantCulture);
        });
        app.Map("/socket", async (HttpContext context) =>
        {
            using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
            byte[] buffer = new byte[1024];
            while (true)
            {
                ValueWebSocketReceiveResult received = await socket.ReceiveAsync(buffer.AsMemory(), context.RequestAborted);
                if (received.MessageType == WebSocketMessageType.Close)
                {
                    return;
                }

                await socket.SendAsync(buffer.AsMemory(0, received.Count), received.MessageType, received.EndOfMessage, context.RequestAborted);
            }
        });
    }
}

/// <summary>
/// Leaves files that say what the module was told of.
/// </summary>
internal sealed class Hooks(IPortal portal) : IPortalModuleHooks
{
    /// <inheritdoc />
    public async Task Settled(CancellationToken cancellation = default)
        => await File.AppendAllTextAsync(Path.Combine(portal.DataFolder, "settled"), portal.IsSettled ? "settled\n" : "unsettled\n", cancellation);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> DeletionWarnings(string userId, CancellationToken cancellation = default)
        => Task.FromResult<IReadOnlyList<string>>([$"The fixture keeps something of {userId}."]);

    /// <inheritdoc />
    public async Task DeleteAccount(string userId, bool withContent, CancellationToken cancellation = default)
        => await File.AppendAllTextAsync(Path.Combine(portal.DataFolder, "deleted"), $"{userId} {withContent}\n", cancellation);

    /// <inheritdoc />
    public async Task Export(string userId, IPortalExport export, CancellationToken cancellation = default)
    {
        await using Stream file = await export.Create("kept.txt", cancellation);
        await file.WriteAsync(Encoding.UTF8.GetBytes($"kept of {userId}"), cancellation);
    }

    /// <inheritdoc />
    public async Task EnterMaintenance(CancellationToken cancellation = default)
        => await File.AppendAllTextAsync(Path.Combine(portal.DataFolder, "entered"), portal.InMaintenance ? "already\n" : "pausing\n", cancellation);

    /// <inheritdoc />
    public async Task Backup(string folder, CancellationToken cancellation = default)
    {
        string kept = Path.Combine(portal.DataFolder, "kept");
        if (File.Exists(kept))
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "kept"), await File.ReadAllTextAsync(kept, cancellation), cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Restore(string folder, CancellationToken cancellation = default)
    {
        string kept = Path.Combine(folder, "kept");
        if (File.Exists(kept))
        {
            await File.WriteAllTextAsync(Path.Combine(portal.DataFolder, "kept"), await File.ReadAllTextAsync(kept, cancellation), cancellation);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<PortalDataItem>> DataItems(CancellationToken cancellation = default)
        => Task.FromResult<IReadOnlyList<PortalDataItem>>([new() { Id = "one", Name = "One", Groups = ["files"], BackupGroup = "archive" }]);

    /// <inheritdoc />
    public async Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default)
        => await File.AppendAllTextAsync(Path.Combine(portal.DataFolder, "disabled"), $"{userId} {disabled}\n", cancellation);
}

/// <summary>
/// Notes each start and whether it was a start in maintenance.
/// </summary>
internal sealed class StartNote(IPortal portal) : IHostedService
{
    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
        => await File.AppendAllTextAsync(Path.Combine(portal.DataFolder, "starts"), portal.InMaintenance ? "idle\n" : "working\n", cancellationToken);

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}

/// <summary>
/// Fails as the module starts.
/// </summary>
internal sealed class FailingService : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
        => throw new InvalidOperationException("The fixture was told not to start.");

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
