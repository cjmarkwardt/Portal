namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Stops a run that has not ended. Whoever started it or a manager may.
/// </summary>
public sealed record StopRun : IRequest<Done>
{
    /// <summary>The run.</summary>
    public required string RunId { get; init; }
}
