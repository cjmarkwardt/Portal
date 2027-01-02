namespace Markwardt.Portal.Dev;

/// <summary>A level of an agent, as records named it while agents had levels.</summary>
internal sealed record LevelPick
{
    /// <summary>The agent.</summary>
    public required string AgentId { get; init; }

    /// <summary>The level.</summary>
    public required string LevelId { get; init; }
}
