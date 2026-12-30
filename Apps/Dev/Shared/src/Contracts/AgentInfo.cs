namespace Markwardt.Portal.Dev.Shared;

/// <summary>An agent: a name and its levels.</summary>
public sealed record AgentInfo
{
    /// <summary>Its identifier, or empty for a new one.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Its levels.</summary>
    public IReadOnlyList<AgentLevel> Levels { get; init; } = [];

    /// <summary>The level selected when the agent is picked.</summary>
    public required string DefaultLevelId { get; init; }
}
