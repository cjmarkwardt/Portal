namespace Markwardt.Portal.Dev.Shared;

/// <summary>Another agent that an agent may hand tasks to.</summary>
public sealed record AgentHelper
{
    /// <summary>The agent that helps, one of the same owner.</summary>
    public required string AgentId { get; init; }

    /// <summary>What to use it for, which the AI goes by.</summary>
    public required string Purpose { get; init; }
}
