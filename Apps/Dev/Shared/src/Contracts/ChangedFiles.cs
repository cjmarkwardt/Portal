namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Altered files.
/// </summary>
public sealed record ChangedFiles
{
    /// <summary>The files.</summary>
    public IReadOnlyList<ChangedFile> Files { get; init; } = [];
}
