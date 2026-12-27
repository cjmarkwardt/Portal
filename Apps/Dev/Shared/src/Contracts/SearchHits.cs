namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Hits.
/// </summary>
public sealed record SearchHits
{
    /// <summary>The hits.</summary>
    public IReadOnlyList<SearchHit> Hits { get; init; } = [];
}
