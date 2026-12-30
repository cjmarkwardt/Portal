namespace Markwardt.Portal.Dev.Shared;

/// <summary>The engines of one group of a level.</summary>
public sealed record UsageGroup
{
    /// <summary>The engines, shown numbered.</summary>
    public IReadOnlyList<UsageEngine> Engines { get; init; } = [];
}
