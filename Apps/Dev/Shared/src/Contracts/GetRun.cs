namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A run.
/// </summary>
public sealed record GetRun : IRequest<RunInfo>
{
    /// <summary>The run.</summary>
    public required string RunId { get; init; }
}
