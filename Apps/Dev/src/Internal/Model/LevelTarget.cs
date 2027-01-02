namespace Markwardt.Portal.Dev;

/// <summary>What a level pointed at: an engine with its settings, or a level of an agent.</summary>
internal sealed record LevelTarget
{
    /// <summary>The engine.</summary>
    public string? EngineId { get; init; }

    /// <summary>The model.</summary>
    public string? Model { get; init; }

    /// <summary>The effort.</summary>
    public string? Effort { get; init; }

    /// <summary>The agent whose level it was.</summary>
    public string? AgentId { get; init; }

    /// <summary>The level.</summary>
    public string? LevelId { get; init; }
}
