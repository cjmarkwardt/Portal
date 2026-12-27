namespace Markwardt.Portal;

/// <summary>
/// What an administrator does with modules.
/// </summary>
internal sealed class ModuleAdminApi(IAppStore apps, IAppManager manager, IReachability reachability, IWaitingUpdates waiting, PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/modules", List);
        endpoints.MapPost("/api/admin/modules", Add);
        endpoints.MapPost("/api/admin/modules/check", CheckAll);
        endpoints.MapPost("/api/admin/modules/install", Install);
        endpoints.MapGet("/api/admin/modules/{id}", Show);
        endpoints.MapPost("/api/admin/modules/{id}/start", (string id, CancellationToken cancellation) => Act(manager.Start(id, cancellation), "Started."));
        endpoints.MapPost("/api/admin/modules/{id}/stop", (string id, CancellationToken cancellation) => Act(manager.Stop(id, cancellation), "Stopped."));
        endpoints.MapPost("/api/admin/modules/{id}/restart", (string id, CancellationToken cancellation) => Act(manager.Start(id, cancellation), "Restarted."));
        endpoints.MapPost("/api/admin/modules/{id}/check", (string id, CancellationToken cancellation) => Act(manager.CheckForUpdate(id, cancellation), "Checked for updates."));
        endpoints.MapPost("/api/admin/modules/{id}/update", (string id, CancellationToken cancellation) => Act(manager.Queue(id, cancellation), "Queued. Restart to apply."));
        endpoints.MapPost("/api/admin/modules/{id}/cancel", (string id, CancellationToken cancellation) => Act(manager.Cancel(id, cancellation), "Cancelled."));
        endpoints.MapPost("/api/admin/modules/{id}/sender", (string id, SenderRequest request, CancellationToken cancellation) => Act(manager.SetSender(id, request.Name, request.Address, cancellation), "Saved."));
        endpoints.MapPost("/api/admin/modules/{id}/token", (string id, TokenRequest request, CancellationToken cancellation) => SetToken(id, request, cancellation));
        endpoints.MapPost("/api/admin/modules/{id}/subdomain", SetSubdomain);
        endpoints.MapPost("/api/admin/modules/{id}/settings", SaveSettings);
        endpoints.MapPost("/api/admin/modules/{id}/delete", Delete);
    }

    private async Task<ModulesView> List(CancellationToken cancellation)
    {
        IReadOnlyList<BundledModule> available = [];
        string? problem = null;
        try
        {
            available = await manager.Available(cancellation);
        }
        catch (PortalException exception)
        {
            problem = exception.Message;
        }

        return new ModulesView
        {
            Modules = [.. (await apps.List(cancellation)).Select(Row)],
            Available = [.. available.Select(module => new BundledRow { Id = module.Id, Name = module.Name })],
            AvailableError = problem,
            Waiting = await waiting.List(cancellation),
        };
    }

    private async Task<IResult> Add(AddModuleRequest request, CancellationToken cancellation)
        => await Installed(await manager.Add(request.Source, request.Subdomain, request.Token, cancellation), cancellation);

    private async Task<IResult> Install(InstallRequest request, CancellationToken cancellation)
    {
        await manager.Install(request.Id, request.Subdomain, cancellation);
        return await Installed(request.Id, cancellation);
    }

    private async Task<IResult> Installed(string id, CancellationToken cancellation)
    {
        AppRecord app = (await apps.Find(id, cancellation))!;
        return await Report(app, app.Error is null ? $"{app.Manifest.Name} {app.Version} installed." : $"{app.Manifest.Name} installed but did not start. {app.Error}", app.Error is not null, $"/admin/modules/{id}", cancellation);
    }

    private async Task<IResult> CheckAll(CancellationToken cancellation)
    {
        await manager.CheckForUpdates(cancellation);
        return Replies.Done("Checked for updates.");
    }

    private async Task<IResult> Show(string id, CancellationToken cancellation)
    {
        if (await apps.Find(id, cancellation) is not { } app)
        {
            return Replies.Refused("That module is not installed.", StatusCodes.Status404NotFound);
        }

        IReadOnlyDictionary<string, string> saved = await apps.Settings(app.Id, cancellation);
        bool isApi = ReleaseSource.ApiOf(app.Repository) is not null;
        return Results.Json(new ModuleDetail
        {
            Module = Row(app),
            Description = app.Manifest.Description,
            Library = app.LibraryVersion,
            IsBundled = app.IsBundled,
            IsEnabled = app.IsEnabled,
            Source = isApi || app.IsBundled ? app.Repository : $"github.com/{app.Repository}",
            SourceUrl = app.IsBundled || isApi ? null : $"https://github.com/{app.Repository}",
            IsApi = isApi && !app.IsBundled,
            HasToken = app.SourceToken is not null,
            Subdomain = app.Subdomain,
            SenderName = app.SenderName,
            SenderAddress = app.SenderAddress,
            Settings =
            [
                .. app.Manifest.Settings.Select(setting => new SettingView
                {
                    Id = setting.Id,
                    Name = setting.Name,
                    Description = setting.Description,
                    IsSecret = setting.Secret,
                    Value = setting.Secret ? string.Empty : saved.GetValueOrDefault(setting.Id, setting.Default),
                    IsSet = saved.ContainsKey(setting.Id),
                }),
            ],
            Permissions = [.. app.Manifest.Permissions.Select(permission => new PermissionView { Id = permission.Id, Name = permission.Name, Description = permission.Description })],
            Log = await manager.Log(app.Id, cancellation),
            Waiting = await waiting.List(cancellation),
        });
    }

    private async Task<IResult> Act(Task action, string done)
    {
        await action;
        return Replies.Done(done);
    }

    private async Task<IResult> SetToken(string id, TokenRequest request, CancellationToken cancellation)
    {
        if (!request.Remove && string.IsNullOrWhiteSpace(request.Token))
        {
            return Replies.Done("Saved.");
        }

        return await Act(manager.SetToken(id, request.Remove ? null : request.Token, cancellation), "Saved.");
    }

    private async Task<IResult> SetSubdomain(string id, SubdomainRequest request, CancellationToken cancellation)
    {
        await manager.SetSubdomain(id, request.Subdomain, cancellation);
        AppRecord app = (await apps.Find(id, cancellation))!;
        return await Report(app, $"Moved to {config.Host(app.Subdomain)}.", false, null, cancellation);
    }

    private async Task<IResult> SaveSettings(string id, SettingsRequest request, CancellationToken cancellation)
    {
        AppRecord app = await apps.Find(id, cancellation) ?? throw new PortalException("That module is not installed.");
        HashSet<string> reset = [.. request.Reset];
        Dictionary<string, string?> values = [];
        foreach (ManifestSetting setting in app.Manifest.Settings)
        {
            if (reset.Contains(setting.Id))
            {
                values[setting.Id] = null;
            }
            else if (request.Values.TryGetValue(setting.Id, out string? value) && !(setting.Secret && value.Length == 0))
            {
                // A value left at the default stays unsaved, so that a later release can change the default.
                values[setting.Id] = !setting.Secret && value == setting.Default ? null : value;
            }
        }

        return await Act(manager.SaveSettings(id, values, cancellation), "Saved.");
    }

    private async Task<IResult> Delete(string id, UninstallRequest request, CancellationToken cancellation)
    {
        await manager.Delete(id, request.Purge, cancellation);
        return Replies.Done("Uninstalled.", url: "/admin/modules");
    }

    // A subdomain the tunnel or DNS sends elsewhere is allowed, but worth saying.
    private async Task<IResult> Report(AppRecord app, string message, bool error, string? url, CancellationToken cancellation)
    {
        bool reachable = await reachability.Reaches(config.Url(app.Subdomain), cancellation);
        return Replies.Done(reachable ? message : $"{message} {config.Url(app.Subdomain)} does not reach this portal; check the tunnel and DNS.", error || !reachable, url);
    }

    private ModuleRow Row(AppRecord app)
        => new()
        {
            Id = app.Id,
            Name = app.Manifest.Name,
            Address = config.Host(app.Subdomain),
            Url = config.Url(app.Subdomain),
            State = manager.State(app.Id) switch
            {
                AppState.Running => "Running",
                AppState.Failed => "Failed",
                _ => app.IsEnabled ? "Not running" : "Stopped",
            },
            Version = app.Version,
            Update = app.HasUpdate ? app.LatestVersion : null,
            Pending = app.PendingVersion,
            Error = app.Error,
        };
}
