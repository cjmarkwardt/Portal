namespace Markwardt.Portal.Modules;

/// <summary>
/// A kind of large data of a module, which portal admins assign to a Space.
/// </summary>
public sealed record ManifestDataGroup
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets whether it has no Space until an admin gives it one, such as backups.</summary>
    public bool IsOptional { get; init; }
}
