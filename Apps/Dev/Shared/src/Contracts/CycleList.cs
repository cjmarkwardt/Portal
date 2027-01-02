namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Missions.
/// </summary>
public sealed record CycleList
{
    /// <summary>Newest first.</summary>
    public IReadOnlyList<CycleSummary> Cycles { get; init; } = [];
}
