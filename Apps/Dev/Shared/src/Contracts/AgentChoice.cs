namespace Markwardt.Portal.Dev.Shared;

/// <summary>An agent that can be picked.</summary>
public sealed record AgentChoice
{
    /// <summary>Its identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Whose it is, or null for a suite agent.</summary>
    public Person? Owner { get; init; }

    /// <summary>The level selected when it is picked.</summary>
    public required string DefaultLevelId { get; init; }

    /// <summary>Its levels.</summary>
    public IReadOnlyList<LevelChoice> Levels { get; init; } = [];
}
