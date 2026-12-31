namespace Markwardt.Portal;

/// <summary>
/// The names of the portal's own large data.
/// </summary>
internal static class PortalData
{
    /// <summary>Gets the name the portal's own data groups are kept under, which no module has.</summary>
    public static string App { get; } = "portal";

    /// <summary>Gets the group of the files of messages.</summary>
    public static string Messages { get; } = "messages";

    /// <summary>Gets the group of the portal's backups.</summary>
    public static string Backups { get; } = "backups";

    /// <summary>Gets the identifier of the Space that is always there.</summary>
    public static string DefaultSpace { get; } = "default";

    /// <summary>Gets the file in a Space's folder that says which Space it is, so that a drive not mounted is told apart.</summary>
    public static string Marker { get; } = ".portal-space";
}
