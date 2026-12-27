namespace Markwardt.Portal.Modules;

/// <summary>
/// Where a module runs: inside the portal, or by itself with stand-ins.
/// </summary>
internal sealed record PortalEnvironment
{
    public required string AppId { get; init; }

    public required string AppName { get; init; }

    public required string DataFolder { get; init; }

    public bool IsHosted { get; init; }

    public PortalManifest? Manifest { get; init; }

    /// <summary>Gets the stand-in user of a module run by itself during development.</summary>
    public PortalUser? DevelopmentUser { get; init; }

    public string? WorkerSocket { get; init; }

    public static PortalEnvironment Read(IConfiguration configuration, IHostEnvironment host)
    {
        string manifestPath = Path.Combine(host.ContentRootPath, PortalProtocol.ManifestFile);
        if (!File.Exists(manifestPath))
        {
            manifestPath = Path.Combine(AppContext.BaseDirectory, PortalProtocol.ManifestFile);
        }

        PortalManifest? manifest = File.Exists(manifestPath) ? PortalManifest.Parse(File.ReadAllText(manifestPath)) : null;

        // The stand-in user is an administrator, so it exists only in development: a misconfigured deployment signs nobody in.
        PortalUser? developer = !host.IsDevelopment() ? null : new PortalUser
        {
            Id = "developer",
            Email = configuration["Portal:Dev:Email"] ?? "developer@localhost",
            IsAdmin = configuration.GetValue("Portal:Dev:Admin", true),
            Permissions = configuration.GetSection("Portal:Dev:Permissions").Get<string[]>() ?? [],
        };

        return new PortalEnvironment
        {
            AppId = manifest?.Id ?? host.ApplicationName,
            AppName = manifest?.Name ?? host.ApplicationName,
            DataFolder = configuration["Portal:Dev:Data"] ?? Path.Combine(host.ContentRootPath, ".portal-data"),
            Manifest = manifest,
            DevelopmentUser = developer,
            WorkerSocket = configuration["Portal:Dev:WorkerSocket"],
        };
    }

    public IEnumerable<KeyValuePair<string, string?>> DefaultSettings(IConfiguration configuration)
        => (Manifest?.Settings ?? [])
            .Where(setting => configuration[$"Settings:{setting.Id}"] is null)
            .Select(setting => KeyValuePair.Create($"Settings:{setting.Id}", (string?)setting.Default));
}
