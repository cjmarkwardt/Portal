namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Merges a complete change, or tries a failed merge again.
/// </summary>
public sealed record MergeChange : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether to merge a change the AI rejected, which takes a manager.</summary>
    public bool Despite { get; init; } = false;
}
