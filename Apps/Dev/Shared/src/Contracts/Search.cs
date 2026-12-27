namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Searches a suite.
/// </summary>
public sealed record Search : IRequest<SearchResults>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }
}
