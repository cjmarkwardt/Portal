namespace Markwardt.Portal.Modules;

/// <summary>
/// A kind of notice a module sends, which each user turns on or off.
/// </summary>
public sealed record ManifestNoticeKind
{
    /// <summary>Gets the identifier, unique among the module's kinds.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name shown in Notice Preferences.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a value indicating whether it is on until a user turns it off.</summary>
    public bool StartsOn { get; init; }
}
