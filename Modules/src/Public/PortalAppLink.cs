namespace Markwardt.Portal.Modules;

/// <summary>
/// An app a user can open.
/// </summary>
public sealed record PortalAppLink
{
    /// <summary>Gets the name of the app.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the address of the app.</summary>
    public required string Url { get; init; }
}
