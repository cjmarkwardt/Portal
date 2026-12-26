namespace Markwardt.Portal.Modules;

/// <summary>
/// A setting the administrator fills in for an app.
/// </summary>
public sealed record ManifestSetting
{
    /// <summary>Gets the identifier, read as <c>Settings:{id}</c> from the app's configuration.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name shown to the administrator.</summary>
    public required string Name { get; init; }

    /// <summary>Gets an explanation shown to the administrator.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the value is never shown again once saved.</summary>
    public bool Secret { get; init; }

    /// <summary>Gets the value used until the administrator gives one.</summary>
    public string Default { get; init; } = string.Empty;
}
