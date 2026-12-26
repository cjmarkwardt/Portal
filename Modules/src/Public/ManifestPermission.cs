namespace Markwardt.Portal.Modules;

/// <summary>
/// A permission an app offers to roles.
/// </summary>
public sealed record ManifestPermission
{
    /// <summary>Gets the identifier the app checks.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name shown to the administrator.</summary>
    public required string Name { get; init; }

    /// <summary>Gets an explanation shown to the administrator.</summary>
    public string Description { get; init; } = string.Empty;
}
