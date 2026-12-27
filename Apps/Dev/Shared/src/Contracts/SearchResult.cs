namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A search result.
/// </summary>
public sealed record SearchResult
{
    /// <summary>change, product, line or release.</summary>
    public required string Kind { get; init; }

    /// <summary>The title.</summary>
    public required string Title { get; init; }

    /// <summary>A matching snippet.</summary>
    public string? Text { get; init; }

    /// <summary>Where it leads, within the web app.</summary>
    public required string Url { get; init; }
}
