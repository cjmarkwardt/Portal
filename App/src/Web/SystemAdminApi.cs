namespace Markwardt.Portal;

/// <summary>
/// The portal itself: its version and updates, and local administration.
/// </summary>
internal sealed class SystemAdminApi(
    IPortalUpdater updater,
    IAppManager apps,
    IAccountService accounts,
    IRestart restart,
    PortalInstance instance,
    IStorageGate gate,
    IMaintenance maintenance,
    PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/system", Show);
        endpoints.MapPost("/api/admin/system/check", Check);
        endpoints.MapPost("/api/admin/system/update", Update);
        endpoints.MapPost("/api/admin/system/cancel", Cancel);
        endpoints.MapPost("/api/admin/system/restart", RestartPortal);
        endpoints.MapPost("/api/admin/system/local/on", (CancellationToken cancellation) => SetLocalAdmin(true, cancellation));
        endpoints.MapPost("/api/admin/system/local/off", (CancellationToken cancellation) => SetLocalAdmin(false, cancellation));
    }

    private async Task<SystemView> Show(CancellationToken cancellation)
    {
        string? latest = await updater.Latest(cancellation);
        return new SystemView
        {
            Version = updater.Version,
            CanUpdate = updater.CanUpdate,
            Latest = latest,
            Update = updater.CanUpdate && ReleaseVersion.IsNewer(latest, updater.Version) && latest != updater.Queued ? latest : null,
            Queued = updater.Queued,
            Failure = await updater.Failure(cancellation),
            LocalAdmin = await accounts.IsLocalAdminEnabled(cancellation),
            LocalUrl = config.LocalUrl,
            InMaintenance = maintenance.IsClosed,
            MaintenanceMessage = maintenance.Message,
        };
    }

    private async Task<IResult> Check(CancellationToken cancellation)
    {
        await updater.Check(cancellation);
        return Replies.Done("Checked for updates.");
    }

    private async Task<IResult> Update(CancellationToken cancellation)
    {
        await updater.Stage(cancellation);
        IReadOnlyList<string> problems = await Problems(cancellation);
        return Replies.Done(problems.Count == 0 ? "Queued. Restart to apply." : $"Queued, with problems. {string.Join(" ", problems)}", problems.Count > 0);
    }

    private async Task<IResult> Cancel(CancellationToken cancellation)
    {
        await updater.Cancel(cancellation);
        return Replies.Done("Cancelled.");
    }

    private async Task<RestartReply> RestartPortal(HttpContext context, RestartRequest request)
    {
        // Restarting now would undo the update that is still starting.
        if (updater.IsUnconfirmed)
        {
            throw new PortalException("The last update is still starting.");
        }

        if (gate.Busy is { } busy)
        {
            throw new PortalException($"The portal is busy {busy}. Restart once that is done.");
        }

        // An update a module does not start with is undone after the restart, so it is still the administrator's call.
        if (!request.Anyway && await Problems(context.RequestAborted) is { Count: > 0 } problems)
        {
            return new RestartReply { Problems = problems };
        }

        context.Response.OnCompleted(() =>
        {
            restart.Request();
            return Task.CompletedTask;
        });
        return new RestartReply { Instance = instance.Id };
    }

    private async Task<IReadOnlyList<string>> Problems(CancellationToken cancellation)
    {
        try
        {
            return await apps.Verify(cancellation);
        }
        catch (PortalException exception)
        {
            return [exception.Message];
        }
    }

    private async Task<IResult> SetLocalAdmin(bool enabled, CancellationToken cancellation)
    {
        await accounts.SetLocalAdmin(enabled, cancellation);
        return Replies.Done(enabled ? "Local admin is on." : "Local admin is off.");
    }
}
