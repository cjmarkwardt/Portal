namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The files of some states of products, and where the suite keeps the content of each.
/// </summary>
public sealed record SourceListing
{
    /// <summary>The files.</summary>
    public IReadOnlyList<StoredSource> Files { get; init; } = [];
}
