namespace Markwardt.Portal.Api;

/// <summary>
/// A module that comes with the portal.
/// </summary>
public sealed record BundledRow
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }
}
