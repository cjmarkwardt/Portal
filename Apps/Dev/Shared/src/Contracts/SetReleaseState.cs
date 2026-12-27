namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Retires or restores a release.
/// </summary>
public sealed record SetReleaseState : IRequest<Done>
{
    /// <summary>The release.</summary>
    public required string ReleaseId { get; init; }

    /// <summary>Whether retired.</summary>
    public required bool Retired { get; init; }
}
