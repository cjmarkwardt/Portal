namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Has a mission's planner answer what it did not.
/// </summary>
public sealed record RetryPlanner : IRequest<Done>
{
    /// <summary>The mission.</summary>
    public required string CycleId { get; init; }
}
