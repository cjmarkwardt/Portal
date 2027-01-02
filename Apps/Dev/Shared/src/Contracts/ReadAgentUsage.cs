namespace Markwardt.Portal.Dev.Shared;

/// <summary>Has the runners read the usage behind an agent afresh.</summary>
public sealed record ReadAgentUsage : IRequest<Done>
{
    /// <summary>The suite it is looked at in, or null for an own agent.</summary>
    public string? SuiteId { get; init; }

    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }
}
