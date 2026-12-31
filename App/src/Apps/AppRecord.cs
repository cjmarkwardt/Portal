namespace Markwardt.Portal;

/// <summary>
/// A module of the portal and what an administrator decided about it.
/// </summary>
internal sealed record AppRecord
{
    /// <summary>Gets what the module says about itself.</summary>
    public required PortalManifest Manifest { get; init; }

    /// <summary>Gets the identifier.</summary>
    public string Id => Manifest.Id;

    /// <summary>Gets the subdomain the module is served on.</summary>
    public required string Subdomain { get; init; }

    /// <summary>Gets a value indicating whether the module is meant to run.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>Gets what last went wrong.</summary>
    public string? Error { get; init; }
}
