namespace Markwardt.Portal.Api;

/// <summary>
/// The settings of a module.
/// </summary>
public sealed record SettingsRequest
{
    /// <summary>Gets the values entered.</summary>
    public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();

    /// <summary>Gets the settings returned to their defaults.</summary>
    public IReadOnlyList<string> Reset { get; init; } = [];
}
