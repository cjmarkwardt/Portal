namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Asks what a job works on.
/// </summary>
public sealed record GetSourceManifest : IRequest<SourceManifest>
{
    /// <summary>The job.</summary>
    public required string JobId { get; init; }
}
