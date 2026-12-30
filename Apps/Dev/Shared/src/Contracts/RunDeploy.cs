namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Runs the deploy of a release that is not deployed again.
/// </summary>
public sealed record RunDeploy : IRequest<Done>
{
    /// <summary>The release.</summary>
    public required string ReleaseId { get; init; }
}
