namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Results.
/// </summary>
public sealed record SearchResults
{
    /// <summary>The results.</summary>
    public IReadOnlyList<SearchResult> Results { get; init; } = [];
}
