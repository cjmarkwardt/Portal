namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Takes a local run to carry out, shown with the run's ticket in place of a registration's token.
/// </summary>
public sealed record ClaimRun : IRequest<RunnerJob>
{
    /// <summary>The run.</summary>
    public required string RunId { get; init; }
}
