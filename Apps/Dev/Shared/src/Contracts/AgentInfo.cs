namespace Markwardt.Portal.Dev.Shared;

/// <summary>An agent: groups of targets that take turns, each group a fallback for those before it, and its settings.</summary>
public sealed record AgentInfo
{
    /// <summary>Its identifier, or empty for a new one.</summary>
    public required string Id { get; init; }

    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>The groups, in order.</summary>
    public IReadOnlyList<IReadOnlyList<AgentTarget>> Groups { get; init; } = [];

    /// <summary>The image engine its work makes images with.</summary>
    public string? ImageEngineId { get; init; }

    /// <summary>Draft, Standard or High, or null for the AI to choose.</summary>
    public string? ImageQuality { get; init; }

    /// <summary>Whether its work may also change images there are, which sends them to the image engine.</summary>
    public bool EditsImages { get; init; }

    /// <summary>How many pieces of work may run at once through it, or null for any number.</summary>
    public int? MaxSessions { get; init; }

    /// <summary>The agents its AI may hand tasks to, of a personal agent.</summary>
    public IReadOnlyList<AgentHelper> Helpers { get; init; } = [];

    /// <summary>Whether its AI may also hand tasks to helpers on its own model.</summary>
    public bool HelpsItself { get; init; } = false;
}
