namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Finds files by name or content.
/// </summary>
public sealed record SearchTree : IRequest<SearchHits>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The state.</summary>
    public required TreeRef Tree { get; init; }

    /// <summary>The text.</summary>
    public required string Query { get; init; }

    /// <summary>Whether to search contents.</summary>
    public required bool Contents { get; init; }
}
