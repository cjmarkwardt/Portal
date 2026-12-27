namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Events.
/// </summary>
public sealed record WorkerEvents
{
    /// <summary>In order.</summary>
    public IReadOnlyList<WorkerEvent> Events { get; init; } = [];
}
