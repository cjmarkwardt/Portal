namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A release's page.
/// </summary>
public sealed record GetRelease : IRequest<ReleaseView>
{
    /// <summary>The release.</summary>
    public required string ReleaseId { get; init; }
}
