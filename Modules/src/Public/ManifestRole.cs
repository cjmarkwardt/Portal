namespace Markwardt.Portal.Modules;

/// <summary>
/// A role a module declares, which portal admins give to users.
/// </summary>
public sealed record ManifestRole
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets what it is for.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Gets the identifiers of the permissions it holds.</summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];
}
