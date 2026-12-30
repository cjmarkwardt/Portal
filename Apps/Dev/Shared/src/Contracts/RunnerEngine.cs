namespace Markwardt.Portal.Dev.Shared;

/// <summary>An engine as the Runner page shows it.</summary>
public sealed record RunnerEngine
{
    /// <summary>The engine.</summary>
    public required EngineInfo Engine { get; init; }

    /// <summary>The names of the person's agents that point at it.</summary>
    public IReadOnlyList<string> Agents { get; init; } = [];
}
