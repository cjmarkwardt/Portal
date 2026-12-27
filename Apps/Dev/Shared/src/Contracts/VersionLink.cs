namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A version a release is linked to.
/// </summary>
public sealed record VersionLink
{
    /// <summary>The other product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Its name.</summary>
    public required string ProductName { get; init; }

    /// <summary>The version.</summary>
    public required string Version { get; init; }
}
