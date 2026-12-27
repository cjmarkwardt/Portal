namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Default engine, model and effort.
/// </summary>
public sealed record AiDefaults
{
    /// <summary>A remote engine, or null to take the level above.</summary>
    public string? EngineId { get; init; }

    /// <summary>A model, or null.</summary>
    public string? Model { get; init; }

    /// <summary>An effort, or null.</summary>
    public string? Effort { get; init; }
}
