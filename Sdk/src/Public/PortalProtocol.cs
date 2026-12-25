namespace Markwardt.Portal.Sdk;

/// <summary>
/// The names both sides of the connection between the portal and an app agree on.
/// </summary>
public static class PortalProtocol
{
    /// <summary>Gets the version of the connection this library speaks; the portal refuses apps speaking one it does not know.</summary>
    public static int Version { get; } = 1;

    /// <summary>Gets the request header carrying the signed-in user, as base64 JSON of a <see cref="PortalIdentity" />.</summary>
    public static string IdentityHeader { get; } = "X-Portal-Identity";

    /// <summary>Gets the prefix of every request header only the portal may set.</summary>
    public static string HeaderPrefix { get; } = "X-Portal-";

    /// <summary>Gets the start of the paths the portal and this library keep for themselves.</summary>
    public static string ReservedPath { get; } = "/_portal";

    /// <summary>Gets the path the portal asks to learn that an app has started.</summary>
    public static string HealthPath { get; } = "/_portal/health";

    /// <summary>Gets the name of the manifest file at the root of an app's release archive.</summary>
    public static string ManifestFile { get; } = "portal-app.json";

    /// <summary>Gets the name of the release asset that holds an app.</summary>
    public static string PackageAsset { get; } = "app.zip";

    /// <summary>Gets the JSON options both sides use.</summary>
    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web);
}
