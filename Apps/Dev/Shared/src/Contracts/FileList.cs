namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Files.
/// </summary>
public sealed record FileList
{
    /// <summary>Folders first.</summary>
    public IReadOnlyList<FileEntry> Files { get; init; } = [];
}
