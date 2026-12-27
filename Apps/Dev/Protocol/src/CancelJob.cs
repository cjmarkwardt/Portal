namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Stops a job, run or build and reports nothing more about it.
/// </summary>
public sealed record CancelJob : IRequest<Done>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }
}
