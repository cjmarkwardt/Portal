namespace Markwardt.Portal.Api;

/// <summary>
/// A role and what it can grant.
/// </summary>
public sealed record RoleDetail
{
    /// <summary>Gets the identifier.</summary>
    public long Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the modules.</summary>
    public required IReadOnlyList<RoleModule> Modules { get; init; }
}
