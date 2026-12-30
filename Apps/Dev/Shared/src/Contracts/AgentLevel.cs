namespace Markwardt.Portal.Dev.Shared;

/// <summary>One level of an agent: groups of targets that take turns, each group a fallback for those before it.</summary>
public sealed record AgentLevel
{
    /// <summary>Its identifier, 32 hexadecimal digits, which the page makes for a new one.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>The groups, in order.</summary>
    public IReadOnlyList<IReadOnlyList<AgentTarget>> Groups { get; init; } = [];

    /// <summary>The image engine work at this level makes images with.</summary>
    public string? ImageEngineId { get; init; }

    /// <summary>The image model, or null for the service's own choice.</summary>
    public string? ImageModel { get; init; }

    /// <summary>Draft, Standard or High, or null for the AI to choose.</summary>
    public string? ImageQuality { get; init; }

    /// <summary>Gets how many pieces of work may run at once through this level, or null for any number.</summary>
    public int? MaxSessions { get; init; }
}
