namespace Markwardt.Portal.Modules;

/// <summary>
/// Lets only users with a permission of the app reach a page or controller action.
/// </summary>
public sealed class PermissionAttribute : AuthorizeAttribute
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PermissionAttribute" /> class.
    /// </summary>
    /// <param name="permission">The identifier of the permission in the manifest.</param>
    public PermissionAttribute(string permission)
        => Policy = $"{Prefix}{permission}";

    internal static string Prefix { get; } = "portal-permission:";
}
