namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The checkpoint.
/// </summary>
public sealed record CheckpointResult
{
    /// <summary>The commit, or null when the change has no copy.</summary>
    public string? Commit { get; init; }

    /// <summary>Whether it differs from where the change started.</summary>
    public bool HasChanges { get; init; } = false;
}
