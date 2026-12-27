namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Waits for events after a number.
/// </summary>
public sealed record GetEvents : IRequest<WorkerEvents>
{
    /// <summary>The last event already handled; earlier ones may be discarded.</summary>
    public long After { get; init; } = 0;
}
