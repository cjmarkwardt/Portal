namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Approves the deploy script a release waits for.
/// </summary>
public sealed record ApproveDeploy : IRequest<Done>
{
    /// <summary>The release.</summary>
    public required string ReleaseId { get; init; }

    /// <summary>The checksum of the content that was read.</summary>
    public required string Hash { get; init; }
}
