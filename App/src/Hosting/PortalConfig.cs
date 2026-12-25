namespace Markwardt.Portal;

/// <summary>
/// The settings file of the portal: how it is reached and where it keeps things. Everything else is set in the admin screens.
/// </summary>
internal sealed partial record PortalConfig
{
    /// <summary>Gets the domain whose subdomains the portal and its apps live on.</summary>
    public string Domain { get; init; } = "localhost";

    /// <summary>Gets the subdomain of the portal itself.</summary>
    public string PortalSubdomain { get; init; } = "portal";

    /// <summary>Gets the loopback port the portal listens on.</summary>
    public int Port { get; init; } = 5080;

    /// <summary>Gets the loopback port of local administration, which needs no sign-in, so nothing is ever forwarded to it.</summary>
    public int LocalPort { get; init; } = 5081;

    /// <summary>Gets the scheme visitors use, which whatever is in front of the portal provides.</summary>
    public string Scheme { get; init; } = "https";

    /// <summary>Gets the port visitors use, when it is not the usual one of the scheme.</summary>
    public int? PublicPort { get; init; }

    /// <summary>Gets the request header carrying the visitor's address, trusted from loopback only.</summary>
    public string? ClientIpHeader { get; init; } = "CF-Connecting-IP";

    /// <summary>Gets the folder of the database and the apps.</summary>
    public string DataFolder { get; init; } = "~/.local/share/portal";

    /// <summary>Gets the folder of the local sockets; by default under the runtime folder of the account.</summary>
    public string? RuntimeFolder { get; init; }

    /// <summary>Gets how apps are run: <c>systemd</c> units of the account, or <c>process</c> children of the portal for development.</summary>
    public string Runner { get; init; } = "systemd";

    /// <summary>Gets the folder unit files are written to.</summary>
    public string UnitFolder { get; init; } = "~/.config/systemd/user";

    /// <summary>Gets the start of the names of the app units.</summary>
    public string UnitPrefix { get; init; } = "portal-app-";

    /// <summary>Gets the GitHub repository the portal updates itself from.</summary>
    public string UpdateRepository { get; init; } = "cjmarkwardt/Portal";

    /// <summary>Gets the address of the GitHub API.</summary>
    public string GitHubApi { get; init; } = "https://api.github.com";

    /// <summary>Gets the <c>dotnet</c> command apps are run with; by default the one of the installed runtime.</summary>
    public string? DotnetPath { get; init; }

    /// <summary>Gets how long an app may take to start before it counts as failed.</summary>
    public int StartTimeoutSeconds { get; init; } = 30;

    /// <summary>Gets the host name of the portal.</summary>
    public string PortalHost => Host(PortalSubdomain);

    /// <summary>Gets the address of the portal.</summary>
    public string PortalUrl => Url(PortalSubdomain);

    /// <summary>Gets the address of local administration on this computer.</summary>
    public string LocalUrl => $"http://localhost:{LocalPort}";

    /// <summary>Gets a value indicating whether visitors use HTTPS.</summary>
    public bool IsSecure => Scheme == "https";

    public static string DefaultPath => Expand("~/.config/portal/config.json");

    public static async Task<PortalConfig> Load(string path, CancellationToken cancellation = default)
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        PortalConfig config = JsonSerializer.Deserialize<PortalConfig>(await File.ReadAllTextAsync(path, cancellation), options)
            ?? throw new FormatException("The config file is empty.");
        return config.Resolve();
    }

    /// <summary>
    /// Checks the values and turns folders into full paths.
    /// </summary>
    /// <returns>The config to use.</returns>
    /// <exception cref="FormatException">A value is not usable.</exception>
    public PortalConfig Resolve()
    {
        if (string.IsNullOrWhiteSpace(Domain) || !Label().IsMatch(PortalSubdomain ?? string.Empty))
        {
            throw new FormatException("The config needs a domain and a portal subdomain of letters, digits and hyphens.");
        }

        if (Scheme is not ("http" or "https") || Runner is not ("systemd" or "process") || Port is < 1 or > 65535)
        {
            throw new FormatException("The scheme is http or https, the runner is systemd or process, and the port is 1 to 65535.");
        }

        if (LocalPort is < 1 or > 65535 || LocalPort == Port)
        {
            throw new FormatException("The local port is 1 to 65535 and differs from the port.");
        }

        string runtime = RuntimeFolder ?? Path.Combine(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Path.Combine(Path.GetTempPath(), $"portal-{Environment.UserName}"), "portal");
        return this with
        {
            Domain = Domain.Trim().Trim('.').ToLowerInvariant(),
            PortalSubdomain = PortalSubdomain!.ToLowerInvariant(),
            DataFolder = Path.GetFullPath(Expand(DataFolder)),
            RuntimeFolder = Path.GetFullPath(Expand(runtime)),
            UnitFolder = Path.GetFullPath(Expand(UnitFolder)),
        };
    }

    public string Host(string subdomain)
        => $"{subdomain}.{Domain}";

    public string Url(string subdomain)
        => PublicPort is { } port ? $"{Scheme}://{Host(subdomain)}:{port}" : $"{Scheme}://{Host(subdomain)}";

    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\z", RegexOptions.IgnoreCase)]
    private static partial Regex Label();

    private static string Expand(string path)
        => path == "~" || path.StartsWith("~/", StringComparison.Ordinal) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + path[1..] : path;
}
