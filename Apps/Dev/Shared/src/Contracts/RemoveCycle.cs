namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a mission with its planner and discussion. Its changes stay.
/// </summary>
public sealed record RemoveCycle : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The mission.</summary>
    public required string CycleId { get; init; }
}
