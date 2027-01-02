namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A state with files altered.
/// </summary>
internal sealed record TreeEdit
{
    /// <summary>The commit or tree altered.</summary>
    public required string From { get; init; }

    /// <summary>The files removed, which goes first.</summary>
    public IReadOnlyList<string> Deleted { get; init; } = [];

    /// <summary>Files given by content the repository already has, which goes last.</summary>
    public IReadOnlyList<TreeEntry> Entries { get; init; } = [];
}
