namespace Markwardt.Portal.Modules;

/// <summary>
/// The names the portal and a module agree on.
/// </summary>
public static class PortalProtocol
{
    /// <summary>Gets the start of the paths the portal keeps for itself.</summary>
    public static string ReservedPath { get; } = "/_portal";

    /// <summary>Gets the name of the manifest file of a module's project.</summary>
    public static string ManifestFile { get; } = "portal-app.json";

    /// <summary>Gets the JSON options for what both sides read and write.</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);
}
