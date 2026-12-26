namespace Markwardt.Portal.Modules;

/// <summary>
/// What the portal knows about the running app, for work that no request started.
/// </summary>
public sealed record PortalAppDetails
{
    /// <summary>Gets the identifier of the app.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name of the app.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the current address of the app.</summary>
    public required string Url { get; init; }

    /// <summary>Gets the address of the portal.</summary>
    public required string PortalUrl { get; init; }
}
