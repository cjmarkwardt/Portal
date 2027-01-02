namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Gets a mission's page.
/// </summary>
public sealed record GetCycle : IRequest<CycleView>
{
    /// <summary>The mission.</summary>
    public required string CycleId { get; init; }
}
