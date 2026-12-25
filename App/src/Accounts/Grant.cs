namespace Markwardt.Portal;

/// <summary>
/// A permission of an app, granted to a role.
/// </summary>
internal sealed record Grant(string AppId, string Permission)
{
    /// <summary>Gets the permission every app has, without which it is hidden and closed.</summary>
    public static string Access { get; } = "access";
}
