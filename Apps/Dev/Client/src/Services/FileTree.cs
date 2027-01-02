namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// A row of a tree of files.
/// </summary>
internal sealed record FileTreeRow
{
    /// <summary>Gets the file or folder.</summary>
    public required FileEntry Entry { get; init; }

    /// <summary>Gets how many folders it is in.</summary>
    public required int Depth { get; init; }

    /// <summary>Gets a value indicating whether it is a folder that shows what it holds.</summary>
    public required bool IsOpen { get; init; }
}

/// <summary>
/// Files as a tree whose folders are read when they are opened.
/// </summary>
internal interface IFileTree
{
    /// <summary>Gets what is shown, from the top down.</summary>
    IReadOnlyList<FileTreeRow> Rows { get; }

    /// <summary>Reads the root and what is open anew.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    Task Refresh(CancellationToken cancellation = default);

    /// <summary>Opens a folder, or closes one that is open.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task Toggle(string folder, CancellationToken cancellation = default);

    /// <summary>Opens the folders a file or folder is in, and the folder itself.</summary>
    /// <param name="path">The file or folder.</param>
    /// <param name="cancellation">Ends the wait.</param>
    Task Reveal(string path, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="list">Reads what a folder holds, the root for an empty path.</param>
internal sealed class FileTree(Func<string, CancellationToken, Task<IReadOnlyList<FileEntry>>> list) : IFileTree
{
    private readonly HashSet<string> open = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<FileEntry>> listed = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public IReadOnlyList<FileTreeRow> Rows => [.. Under(string.Empty, 0)];

    /// <inheritdoc />
    public async Task Refresh(CancellationToken cancellation = default)
    {
        Dictionary<string, IReadOnlyList<FileEntry>> next = new(StringComparer.Ordinal) { [string.Empty] = await list(string.Empty, cancellation) };

        // Parents come before what they hold, so that a folder no longer there is not asked for.
        foreach (string folder in open.Order(StringComparer.Ordinal).ToList())
        {
            if (next.TryGetValue(Parent(folder), out IReadOnlyList<FileEntry>? holding) && holding.Any(entry => entry.IsFolder && entry.Path == folder))
            {
                next[folder] = await list(folder, cancellation);
            }
            else
            {
                open.Remove(folder);
            }
        }

        listed.Clear();
        foreach ((string folder, IReadOnlyList<FileEntry> entries) in next)
        {
            listed[folder] = entries;
        }
    }

    /// <inheritdoc />
    public async Task Toggle(string folder, CancellationToken cancellation = default)
    {
        if (!open.Remove(folder))
        {
            await Open(folder, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Reveal(string path, CancellationToken cancellation = default)
    {
        string[] names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (int depth = 1; depth <= names.Length; depth++)
        {
            string step = string.Join('/', names[..depth]);
            if (!listed.TryGetValue(Parent(step), out IReadOnlyList<FileEntry>? holding) || !holding.Any(entry => entry.IsFolder && entry.Path == step))
            {
                return;
            }

            await Open(step, cancellation);
        }
    }

    private async Task Open(string folder, CancellationToken cancellation = default)
    {
        if (!listed.ContainsKey(folder))
        {
            listed[folder] = await list(folder, cancellation);
        }

        open.Add(folder);
    }

    private string Parent(string path) => path.Contains('/', StringComparison.Ordinal) ? path[..path.LastIndexOf('/')] : string.Empty;

    private IEnumerable<FileTreeRow> Under(string folder, int depth)
    {
        foreach (FileEntry entry in listed.GetValueOrDefault(folder) ?? [])
        {
            bool isOpen = entry.IsFolder && open.Contains(entry.Path);
            yield return new() { Entry = entry, Depth = depth, IsOpen = isOpen };
            if (isOpen)
            {
                foreach (FileTreeRow row in Under(entry.Path, depth + 1))
                {
                    yield return row;
                }
            }
        }
    }
}
