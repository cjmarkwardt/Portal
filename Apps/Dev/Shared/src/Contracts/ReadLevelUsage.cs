namespace Markwardt.Portal.Dev.Shared;

/// <summary>Has the runners read the usage behind a level afresh.</summary>
public sealed record ReadLevelUsage : IRequest<Done>
{
    /// <summary>The suite it is looked at in, or null for an own agent.</summary>
    public string? SuiteId { get; init; }

    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }

    /// <summary>The level.</summary>
    public required string LevelId { get; init; }
}
