namespace Markwardt.Portal.Modules;

/// <summary>
/// The names the portal and a module agree on.
/// </summary>
public static class PortalProtocol
{
    /// <summary>
    /// Gets the newest version of how the portal runs modules. A module asks for it when it is open or has a worker,
    /// and a portal refuses a module that asks for one it does not know.
    /// </summary>
    public static int Version { get; } = 2;

    /// <summary>Gets the oldest version a module may ask for that the portal still runs.</summary>
    public static int MinimumVersion { get; } = 1;

    /// <summary>Gets the start of the paths the portal keeps for itself.</summary>
    public static string ReservedPath { get; } = "/_portal";

    /// <summary>Gets the name of the manifest file of a module's project.</summary>
    public static string ManifestFile { get; } = "portal-app.json";

    /// <summary>Gets the name of the release asset that holds a module.</summary>
    public static string PackageAsset { get; } = "app.dll";

    /// <summary>Gets the JSON options for what both sides read and write.</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);
}
