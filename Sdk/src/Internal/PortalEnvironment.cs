namespace Markwardt.Portal.Sdk;

/// <summary>
/// What the portal told the process it started, or stand-ins when the app runs by itself.
/// </summary>
internal sealed record PortalEnvironment
{
    public required string AppId { get; init; }

    public required string AppName { get; init; }

    public required string DataFolder { get; init; }

    public string? ListenSocket { get; init; }

    public string? ApiSocket { get; init; }

    public string? ApiKey { get; init; }

    public string? SettingsFile { get; init; }

    public PortalManifest? Manifest { get; init; }

    /// <summary>Gets the stand-in user of an app run by itself during development.</summary>
    public PortalUser? DevelopmentUser { get; init; }

    public bool IsHosted => ApiSocket is not null;

    public string SdkVersion { get; } = typeof(PortalEnvironment).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    public static PortalEnvironment Read(IConfiguration configuration, IHostEnvironment host)
    {
        if (configuration["PORTAL_API_SOCKET"] is { Length: > 0 } api)
        {
            string id = Required(configuration, "PORTAL_APP_ID");
            return new PortalEnvironment
            {
                AppId = id,
                AppName = id,
                DataFolder = Required(configuration, "PORTAL_DATA"),
                ListenSocket = Required(configuration, "PORTAL_SOCKET"),
                ApiSocket = api,
                ApiKey = Required(configuration, "PORTAL_API_KEY"),
                SettingsFile = Required(configuration, "PORTAL_SETTINGS"),
            };
        }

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
            DataFolder = configuration["PORTAL_DATA"] ?? Path.Combine(host.ContentRootPath, ".portal-data"),
            Manifest = manifest,
            DevelopmentUser = developer,
        };
    }

    public IEnumerable<KeyValuePair<string, string?>> DefaultSettings(IConfiguration configuration)
        => (Manifest?.Settings ?? [])
            .Where(setting => configuration[$"Settings:{setting.Id}"] is null)
            .Select(setting => KeyValuePair.Create($"Settings:{setting.Id}", (string?)setting.Default));

    private static string Required(IConfiguration configuration, string name)
        => configuration[name] is { Length: > 0 } value ? value : throw new InvalidOperationException($"The portal did not set {name}.");
}
