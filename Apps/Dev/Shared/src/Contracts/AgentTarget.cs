namespace Markwardt.Portal.Dev.Shared;

/// <summary>What an agent points at: an engine with its settings, or another agent.</summary>
public sealed record AgentTarget
{
    /// <summary>The engine, in a personal agent.</summary>
    public string? EngineId { get; init; }

    /// <summary>The provider model and version, a general choice, or the local model. Null for Balanced, or for what a local server picks.</summary>
    public string? Model { get; init; }

    /// <summary>The effort, by name or a general choice, or null for High.</summary>
    public string? Effort { get; init; }

    /// <summary>The other agent.</summary>
    public string? AgentId { get; init; }
}
