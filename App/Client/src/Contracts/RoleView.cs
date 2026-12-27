namespace Markwardt.Portal.Api;

/// <summary>
/// A role.
/// </summary>
public sealed record RoleView
{
    /// <summary>Gets the identifier.</summary>
    public long Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a value indicating whether it passes every check.</summary>
    public bool IsAdmin { get; init; }
}
