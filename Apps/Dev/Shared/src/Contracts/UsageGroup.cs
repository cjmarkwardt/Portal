namespace Markwardt.Portal.Dev.Shared;

/// <summary>The engines of one group of an agent.</summary>
public sealed record UsageGroup
{
    /// <summary>What its engines run, each once.</summary>
    public IReadOnlyList<AgentModel> Models { get; init; } = [];

    /// <summary>The engines, shown numbered.</summary>
    public IReadOnlyList<UsageEngine> Engines { get; init; } = [];
}
