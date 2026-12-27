namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's page.
/// </summary>
public sealed record GetSuite : IRequest<SuiteView>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
