namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Gives up the answer a mission's planner is at or waits to give.
/// </summary>
public sealed record StopPlanner : IRequest<Done>
{
    /// <summary>The mission.</summary>
    public required string CycleId { get; init; }
}
