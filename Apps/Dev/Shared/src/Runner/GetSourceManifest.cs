namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The files of a job's copy.
/// </summary>
public sealed record GetSourceManifest : IRequest<SourceManifest>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }
}
