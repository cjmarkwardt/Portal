namespace Markwardt.Portal.Api;

/// <summary>
/// Installing a module that comes with the portal.
/// </summary>
public sealed record InstallRequest
{
    /// <summary>Gets the module.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the subdomain.</summary>
    public required string Subdomain { get; init; }
}
