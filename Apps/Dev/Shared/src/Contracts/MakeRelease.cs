namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Releases a line.
/// </summary>
public sealed record MakeRelease : IRequest<IdResult>
{
    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>Notes.</summary>
    public string Notes { get; init; } = "";

    /// <summary>Added links.</summary>
    public IReadOnlyList<VersionLink> Links { get; init; } = [];
}
