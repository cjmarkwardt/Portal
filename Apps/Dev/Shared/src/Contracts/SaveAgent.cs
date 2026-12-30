namespace Markwardt.Portal.Dev.Shared;

/// <summary>Adds or changes a personal agent, or a suite agent.</summary>
public sealed record SaveAgent : IRequest<IdResult>
{
    /// <summary>The suite of a suite agent, or null for a personal one.</summary>
    public string? SuiteId { get; init; }

    /// <summary>The agent.</summary>
    public required AgentInfo Agent { get; init; }
}
