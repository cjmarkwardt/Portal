namespace Markwardt.Portal.Fixture;

/// <summary>
/// A module that does what tests ask a module to do, and misbehaves as its <c>behavior</c> setting says: it fails to
/// <c>load</c> or to <c>start</c>.
/// </summary>
internal sealed class FixtureModule : IPortalModule
{
    /// <summary>Gets the module's identifier.</summary>
    internal const string Key = "fixture";

    /// <inheritdoc />
    public PortalManifest Manifest { get; } = new()
    {
        Id = Key,
        Name = "Fixture",
        Description = "A module for tests.",
        Permissions = [new() { Id = "reports", Name = "Reports" }],
        Roles = [new() { Id = "reader", Name = "Reader" }, new() { Id = "reporter", Name = "Reporter", Permissions = ["reports"] }],
        PublicPaths = ["/open"],
        DataGroups = [new() { Id = "files", Name = "Files" }, new() { Id = "archive", Name = "Archive", IsOptional = true }],
        Settings = [new() { Id = "word", Name = "Word", Default = "first" }, new() { Id = "behavior", Name = "Behavior", Default = "fine" }, new() { Id = "api-key", Name = "API Key", Secret = true }],
    };

    /// <inheritdoc />
    public void Add(IServiceCollection services)
    {
        services.AddKeyedSingleton<IPortalModuleHooks, Hooks>(Key);
        services.AddKeyedTransient<IHostedService, StartNote>(Key);
        services.AddKeyedTransient<IHostedService, FailingService>(Key);
    }

    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/", ([FromKeyedServices(Key)] IPortal portal) => portal.Setting("word"));
        app.MapGet("/throw", string () => throw new InvalidOperationException("The fixture was asked to throw."));
        app.MapGet("/open", (HttpContext context) => context.PortalUser?.Email ?? "anonymous");
        app.MapGet("/reports", () => "reports").RequirePermission("reports");
        app.MapGet("/who", (HttpContext context) => Results.Json(new
        {
            context.PortalUser?.Email,
            Permissions = context.PortalUser?.Permissions ?? [],
            context.PortalIdentity?.PortalUrl,
            context.PortalIdentity?.AppUrl,
        }));
        app.MapGet("/request", (HttpContext context) => Results.Json(new
        {
            Forwarded = context.Request.Headers["X-Forwarded-For"].ToString(),
            Client = context.Connection.RemoteIpAddress?.ToString(),
            Cookie = context.Request.Headers.Cookie.ToString(),
        }));
        app.MapPost("/visit", async ([FromKeyedServices(Key)] IPortal portal, CancellationToken cancellation) =>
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
internal sealed class Hooks([FromKeyedServices(FixtureModule.Key)] IPortal portal) : IPortalModuleHooks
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
internal sealed class StartNote([FromKeyedServices(FixtureModule.Key)] IPortal portal) : IHostedService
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
internal sealed class FailingService([FromKeyedServices(FixtureModule.Key)] IPortal portal) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
        => portal.Setting("behavior") == "start" ? throw new InvalidOperationException("The fixture was told not to start.") : Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
