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

    /// <summary>The files written from files of this computer.</summary>
    public IReadOnlyList<TreeFile> Files { get; init; } = [];

    /// <summary>Files given by content the repository already has, which goes last.</summary>
    public IReadOnlyList<TreeEntry> Entries { get; init; } = [];
}

/// <summary>
/// The files sent back, as an edit of a state.
/// </summary>
internal static class ApplyWorkExtensions
{
    extension(ApplyWork work)
    {
        /// <summary>The work done to a state of its product.</summary>
        /// <param name="from">The state.</param>
        /// <returns>The edit.</returns>
        public TreeEdit Edit(string from)
            => new()
            {
                From = from,
                Deleted = work.Deleted,
                Files =
                [
                    .. work.Changed.Where(file => file.Product.Length == 0 || file.Product == work.Product.Name).Select(file =>
                    {
                        // The files lie by their paths, under the product's folder when those of what it uses are beside them.
                        string path = file.Path.AsRelativePath();
                        string source = Path.Combine(work.Folder, path);
                        return new TreeFile { Path = path, Source = File.Exists(source) ? source : Path.Combine(work.Folder, file.Product, path), IsExecutable = file.IsExecutable };
                    })
                ]
            };
    }
}
