namespace Markwardt.Portal.Modules;

/// <summary>
/// Requires a permission of the app.
/// </summary>
internal sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;
