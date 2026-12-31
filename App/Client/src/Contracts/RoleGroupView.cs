namespace Markwardt.Portal.Api;

/// <summary>
/// The roles of the portal or of one module.
/// </summary>
public sealed record RoleGroupView
{
    /// <summary>Gets the module, or nothing for the portal's own.</summary>
    public required string Module { get; init; }

    /// <summary>Gets the name of the portal or module.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the roles.</summary>
    public required IReadOnlyList<RoleOptionView> Roles { get; init; }
}
