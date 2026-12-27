namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Edits notes and links of a release not yet published.
/// </summary>
public sealed record EditRelease : IRequest<Done>
{
    /// <summary>The release.</summary>
    public required string ReleaseId { get; init; }

    /// <summary>Notes.</summary>
    public required string Notes { get; init; }

    /// <summary>Links.</summary>
    public IReadOnlyList<VersionLink> Links { get; init; } = [];
}
