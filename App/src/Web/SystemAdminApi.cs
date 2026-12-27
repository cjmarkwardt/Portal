namespace Markwardt.Portal;

/// <summary>
/// The portal itself: its version and updates, local administration and the GitHub token.
/// </summary>
internal sealed class SystemAdminApi(
    IPortalUpdater updater,
    IAppManager apps,
    IAccountService accounts,
    ISettingsStore settings,
    IWaitingUpdates waiting,
    IRestart restart,
    PortalInstance instance,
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
        endpoints.MapPost("/api/admin/system/token", SetToken);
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
            HasToken = await settings.Get(ReleaseSource.TokenSetting, cancellation) is not null,
            LocalAdmin = await accounts.IsLocalAdminEnabled(cancellation),
            LocalUrl = config.LocalUrl,
            Waiting = await waiting.List(cancellation),
        };
    }

    private async Task<IResult> Check(CancellationToken cancellation)
    {
        await updater.Check(cancellation);
        return Replies.Done("Checked for updates.");
    }

    private async Task<IResult> Update(CancellationToken cancellation)
    {
        IReadOnlyList<string> unqueued = await apps.UpdatePortal(cancellation);
        List<string> problems = [.. unqueued, .. await Problems(cancellation)];
        return Replies.Done(problems.Count == 0 ? "Queued. Restart to apply." : $"Queued, with problems. {string.Join(" ", problems.Distinct())}", problems.Count > 0);
    }

    private async Task<IResult> Cancel(CancellationToken cancellation)
    {
        await apps.CancelPortal(cancellation);
        return Replies.Done("Cancelled.");
    }

    private async Task<RestartReply> RestartPortal(HttpContext context, RestartRequest request)
    {
        // What does not load goes back to its old version after a restart, so it is still the administrator's call.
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

    private async Task<IResult> SetToken(TokenRequest request, CancellationToken cancellation)
    {
        string token = (request.Token ?? string.Empty).Trim();
        if (request.Remove)
        {
            await settings.Set(ReleaseSource.TokenSetting, null, cancellation);
        }
        else if (token.Length > 0)
        {
            await settings.Set(ReleaseSource.TokenSetting, token.All(character => char.IsAsciiLetterOrDigit(character) || character == '_') ? token : throw new PortalException("That does not look like a token."), cancellation);
        }

        return Replies.Done("Saved.");
    }

    private async Task<IResult> SetLocalAdmin(bool enabled, CancellationToken cancellation)
    {
        await accounts.SetLocalAdmin(enabled, cancellation);
        return Replies.Done(enabled ? "Local admin is on." : "Local admin is off.");
    }
}
