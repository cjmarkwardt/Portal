namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What of a folder is only on the runner's computer.
/// </summary>
public sealed record LocalListing
{
    /// <summary>When the checkpoint the folder was last run on was made.</summary>
    public DateTimeOffset? CheckpointTime { get; init; }

    /// <summary>The files and folders that are not among the change's, folders first; none where the change was not run here.</summary>
    public IReadOnlyList<FileEntry> Files { get; init; } = [];
}
