namespace Markwardt.Portal.Api;

/// <summary>
/// A setting of a module.
/// </summary>
public sealed record SettingView
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the description.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the value is never shown.</summary>
    public bool IsSecret { get; init; }

    /// <summary>Gets the value, which is empty for a secret.</summary>
    public string Value { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether a value is saved.</summary>
    public bool IsSet { get; init; }
}
