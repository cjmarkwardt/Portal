namespace Markwardt.Portal;

/// <summary>
/// A module to test-load.
/// </summary>
internal sealed record ModuleToCheck
{
    /// <summary>Gets the identifier of the app.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the module's file, which earlier portals name and this one does not need.</summary>
    public string File { get; init; } = string.Empty;

    /// <summary>Gets the values of its settings.</summary>
    public required IReadOnlyDictionary<string, string> Settings { get; init; }
}
