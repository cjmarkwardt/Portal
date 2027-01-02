namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a developer may choose from for a mission.
/// </summary>
public sealed record CycleOptions
{
    /// <summary>The lines in use, newest first.</summary>
    public IReadOnlyList<LineSummary> Lines { get; init; } = [];

    /// <summary>The shared agents, those of the suite first.</summary>
    public IReadOnlyList<AgentChoice> Agents { get; init; } = [];

    /// <summary>The agents a mission without any of its own uses, in groups that take turns and fall back.</summary>
    public IReadOnlyList<IReadOnlyList<string>> DefaultAgentIds { get; init; } = [];

    /// <summary>Whether the viewer may turn on auto merge.</summary>
    public bool CanMerge { get; init; } = false;

    /// <summary>Whether the viewer may dictate what is said to the planner.</summary>
    public bool CanDictate { get; init; } = false;
}
