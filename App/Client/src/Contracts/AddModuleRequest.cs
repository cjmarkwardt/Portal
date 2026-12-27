namespace Markwardt.Portal.Api;

/// <summary>
/// Installing a module from a repository or a release address.
/// </summary>
public sealed record AddModuleRequest
{
    /// <summary>Gets the address.</summary>
    public required string Source { get; init; }

    /// <summary>Gets the subdomain.</summary>
    public required string Subdomain { get; init; }

    /// <summary>Gets the token of a release address.</summary>
    public string? Token { get; init; }
}
