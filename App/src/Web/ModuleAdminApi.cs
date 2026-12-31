namespace Markwardt.Portal;

/// <summary>
/// What an administrator does with modules.
/// </summary>
internal sealed class ModuleAdminApi(IAppStore apps, IAppManager manager, PortalConfig config) : IEndpointGroup
{
    /// <inheritdoc />
    public void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/admin/modules", List);
        endpoints.MapGet("/api/admin/modules/{id}", Show);
        endpoints.MapPost("/api/admin/modules/{id}/enable", (string id, CancellationToken cancellation) => Act(manager.Start(id, cancellation), "Enabled."));
        endpoints.MapPost("/api/admin/modules/{id}/disable", (string id, CancellationToken cancellation) => Act(manager.Stop(id, cancellation), "Disabled."));
        endpoints.MapPost("/api/admin/modules/{id}/subdomain", SetSubdomain);
        endpoints.MapPost("/api/admin/modules/{id}/settings", SaveSettings);
    }

    private async Task<ModulesView> List(CancellationToken cancellation)
        => new() { Modules = [.. (await apps.List(cancellation)).Select(Row)] };

    private async Task<IResult> Show(string id, CancellationToken cancellation)
    {
        if (await apps.Find(id, cancellation) is not { } app)
        {
            return Replies.Refused("There is no such module.", StatusCodes.Status404NotFound);
        }

        IReadOnlyDictionary<string, string> saved = await apps.Settings(app.Id, cancellation);
        return Results.Json(new ModuleDetail
        {
            Module = Row(app),
            Description = app.Manifest.Description,
            IsEnabled = app.IsEnabled,
            Subdomain = app.Subdomain,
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
            Log = await manager.Log(app.Id, cancellation),
        });
    }

    private async Task<IResult> Act(Task action, string done)
    {
        await action;
        return Replies.Done(done);
    }

    private async Task<IResult> SetSubdomain(string id, SubdomainRequest request, CancellationToken cancellation)
    {
        await manager.SetSubdomain(id, request.Subdomain, cancellation);
        AppRecord app = (await apps.Find(id, cancellation))!;
        return Replies.Done($"Moved to {config.Host(app.Subdomain)}.");
    }

    private async Task<IResult> SaveSettings(string id, SettingsRequest request, CancellationToken cancellation)
    {
        AppRecord app = await apps.Find(id, cancellation) ?? throw new PortalException("There is no such module.");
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
                _ => app.IsEnabled ? "Not Running" : "Disabled",
            },
            Error = app.Error,
        };
}
