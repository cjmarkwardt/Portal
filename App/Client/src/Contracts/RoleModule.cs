namespace Markwardt.Portal.Api;

/// <summary>
/// What a role grants of one module.
/// </summary>
public sealed record RoleModule
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the permissions, access first.</summary>
    public required IReadOnlyList<PermissionView> Permissions { get; init; }
}
