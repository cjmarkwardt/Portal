namespace Markwardt.Portal.Dev.Shared;

/// <summary>What a level points at: an engine with its settings, or a level of an agent.</summary>
public sealed record AgentTarget
{
    /// <summary>The engine, in a personal agent.</summary>
    public string? EngineId { get; init; }

    /// <summary>The provider model and version, or the local model. Null for the provider's own choice.</summary>
    public string? Model { get; init; }

    /// <summary>The effort, or null for the provider's own choice.</summary>
    public string? Effort { get; init; }

    /// <summary>The agent whose level it is.</summary>
    public string? AgentId { get; init; }

    /// <summary>The level.</summary>
    public string? LevelId { get; init; }
}
