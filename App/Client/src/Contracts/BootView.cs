namespace Markwardt.Portal.Api;

/// <summary>
/// What the web app asks first: where it is, which decides what it shows.
/// </summary>
public sealed record BootView
{
    /// <summary>Gets the domain the portal is served below.</summary>
    public required string Domain { get; init; }

    /// <summary>Gets the address of the portal's own host.</summary>
    public required string PortalUrl { get; init; }

    /// <summary>Gets the version of the portal that answered.</summary>
    public required string Version { get; init; }

    /// <summary>Gets the module whose address this is, or <see langword="null" /> at the portal's own.</summary>
    public string? Module { get; init; }

    /// <summary>Gets what is said about the maintenance under way, or <see langword="null" /> when there is none.</summary>
    public string? Notice { get; init; }
}
