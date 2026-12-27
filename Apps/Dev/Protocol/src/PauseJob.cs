namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Pauses a job, which ends with Paused, or with Completed when it finishes first.
/// </summary>
public sealed record PauseJob : IRequest<Done>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }

    /// <summary>Whether to cut it off at once.</summary>
    public required bool Hard { get; init; }
}
