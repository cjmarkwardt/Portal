namespace Markwardt.Portal.Dev.Shared;

/// <summary>Gets the agents of a suite.</summary>
public sealed record GetSuiteAgents : IRequest<SuiteAgentsView>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }
}
