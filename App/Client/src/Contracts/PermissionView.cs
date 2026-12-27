namespace Markwardt.Portal.Api;

/// <summary>
/// A permission.
/// </summary>
public sealed record PermissionView
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the description.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the role grants it.</summary>
    public bool Granted { get; init; }
}
