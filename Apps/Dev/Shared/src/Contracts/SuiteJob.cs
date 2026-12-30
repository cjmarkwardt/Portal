namespace Markwardt.Portal.Dev.Shared;

/// <summary>Who does a suite job.</summary>
public sealed record SuiteJob
{
    /// <summary>The job.</summary>
    public required SuiteJobKind Kind { get; init; }

    /// <summary>Agents and levels in groups that take turns and fall back. Empty for the default.</summary>
    public IReadOnlyList<IReadOnlyList<AgentPick>> Groups { get; init; } = [];
}
