namespace Markwardt.Portal.Dev.Shared;

/// <summary>A level of an agent.</summary>
public sealed record AgentPick
{
    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }

    /// <summary>The level.</summary>
    public required string LevelId { get; init; }
}
