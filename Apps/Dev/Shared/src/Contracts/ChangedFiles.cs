namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Altered files.
/// </summary>
public sealed record ChangedFiles
{
    /// <summary>What they are of, which is another once anything is altered.</summary>
    public string Version { get; init; } = "";

    /// <summary>Whether the version is the one already known, whose files are not given again.</summary>
    public bool IsSame { get; init; } = false;

    /// <summary>The files.</summary>
    public IReadOnlyList<ChangedFile> Files { get; init; } = [];
}
