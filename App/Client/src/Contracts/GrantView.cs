namespace Markwardt.Portal.Api;

/// <summary>
/// A permission of a module.
/// </summary>
public sealed record GrantView
{
    /// <summary>Gets the module.</summary>
    public required string Module { get; init; }

    /// <summary>Gets the permission.</summary>
    public required string Permission { get; init; }
}
