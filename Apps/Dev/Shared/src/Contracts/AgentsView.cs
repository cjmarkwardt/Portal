namespace Markwardt.Portal.Dev.Shared;

/// <summary>The Agents page: a person's own agents and what they can point at.</summary>
public sealed record AgentsView
{
    /// <summary>Their agents.</summary>
    public IReadOnlyList<AgentView> Agents { get; init; } = [];

    /// <summary>Their engines.</summary>
    public IReadOnlyList<EngineChoice> Engines { get; init; } = [];

    /// <summary>Their image engines.</summary>
    public IReadOnlyList<ImageChoice> ImageEngines { get; init; } = [];
}
