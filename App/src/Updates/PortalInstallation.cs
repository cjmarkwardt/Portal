namespace Markwardt.Portal;

/// <summary>
/// The file the portal runs from and its version.
/// </summary>
internal sealed record PortalInstallation
{
    /// <summary>Gets the executable, or <see langword="null" /> when the portal does not run from a release.</summary>
    public required string? Executable { get; init; }

    /// <summary>Gets the running version.</summary>
    public required string Version { get; init; }

    /// <summary>Reads the installation this process runs from.</summary>
    public static PortalInstallation Current()
    {
        string? path = System.Environment.ProcessPath;
        return new PortalInstallation
        {
            // A development build has an executable of the same name, but with its assemblies beside it instead of inside it.
            Executable = path is not null && Path.GetFileName(path) == AssetName && !File.Exists($"{path}.dll") ? path : null,
            Version = typeof(PortalInstallation).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0",
        };
    }

    /// <summary>Gets the name of the executable, in an installation and as a release asset.</summary>
    public static string AssetName => "Markwardt.Portal";
}
