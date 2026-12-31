namespace Markwardt.Portal;

/// <summary>
/// The portal itself: its version and updates, and local administration.
/// </summary>
internal sealed class SystemAdminApi(
    IPortalUpdater updater,
    IAccountService accounts,
    IRestart restart,
    PortalInstance instance,
    IStorageGate gate,
    IMaintenance maintenance,
    IAdminNotices admins,
    PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/_portal/admin/system", Show);
        endpoints.MapPost("/_portal/admin/system/check", Check);
        endpoints.MapPost("/_portal/admin/system/update", Update);
        endpoints.MapPost("/_portal/admin/system/cancel", Cancel);
        endpoints.MapPost("/_portal/admin/system/restart", RestartPortal);
        endpoints.MapPost("/_portal/admin/system/local/on", (CancellationToken cancellation) => SetLocalAdmin(true, cancellation));
        endpoints.MapPost("/_portal/admin/system/local/off", (CancellationToken cancellation) => SetLocalAdmin(false, cancellation));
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
        await admins.Check(cancellation);
        return Replies.Done("Checked for updates.");
    }

    private async Task<IResult> Update(CancellationToken cancellation)
    {
        await updater.Stage(cancellation);
        return Replies.Done("Queued. Restart to apply.");
    }

    private async Task<IResult> Cancel(CancellationToken cancellation)
    {
        await updater.Cancel(cancellation);
        return Replies.Done("Cancelled.");
    }

    private RestartReply RestartPortal(HttpContext context)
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

        context.Response.OnCompleted(() =>
        {
            restart.Request();
            return Task.CompletedTask;
        });
        return new RestartReply { Instance = instance.Id };
    }

    private async Task<IResult> SetLocalAdmin(bool enabled, CancellationToken cancellation)
    {
        await accounts.SetLocalAdmin(enabled, cancellation);
        return Replies.Done(enabled ? "Local admin is on." : "Local admin is off.");
    }
}
