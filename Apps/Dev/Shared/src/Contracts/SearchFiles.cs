namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Finds files by name or content.
/// </summary>
public sealed record SearchFiles : IRequest<SearchHits>
{
    /// <summary>What to search.</summary>
    public required FileTarget Target { get; init; }

    /// <summary>The text.</summary>
    public required string Query { get; init; }

    /// <summary>Whether to search contents.</summary>
    public bool Contents { get; init; } = false;
}
