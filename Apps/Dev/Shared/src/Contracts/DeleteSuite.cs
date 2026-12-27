namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Deletes a retired suite.
/// </summary>
public sealed record DeleteSuite : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
