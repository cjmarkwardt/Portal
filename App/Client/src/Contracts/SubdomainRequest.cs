namespace Markwardt.Portal.Api;

/// <summary>
/// A subdomain.
/// </summary>
public sealed record SubdomainRequest
{
    /// <summary>Gets the subdomain.</summary>
    public required string Subdomain { get; init; }
}
