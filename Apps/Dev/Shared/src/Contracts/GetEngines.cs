namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite's engines.
/// </summary>
public sealed record GetEngines : IRequest<EnginesView>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
