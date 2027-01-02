namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Makes states of a product in its repository alone, writing only the folders they alter.
/// </summary>
internal interface ITreeWriter
{
    /// <summary>Writes the files of a state with some of them altered.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="edit">The state and what is altered.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The tree, which no commit holds yet.</returns>
    /// <exception cref="WorkerException">A file to write is not there.</exception>
    Task<string> Write(SuiteSpace space, string productId, TreeEdit edit, CancellationToken cancellation = default);

}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
internal sealed class TreeWriter(IGit git) : ITreeWriter
{
    private readonly string folderMode = "040000";

    /// <inheritdoc />
    public async Task<string> Write(SuiteSpace space, string productId, TreeEdit edit, CancellationToken cancellation = default)
    {
        string directory = space.Repository(productId);
        Node root = new();

        foreach (string path in edit.Deleted)
        {
            root.Put(path.AsRelativePath().Split('/'), null);
        }

        foreach (TreeEntry entry in edit.Entries)
        {
            root.Put(entry.Path.AsRelativePath().Split('/'), (entry.Mode, entry.Blob));
        }

        string from = (await git.Run(space, new GitCall { Directory = directory, Arguments = ["rev-parse", "--verify", "--end-of-options", $"{edit.From}^{{tree}}"] }, cancellation)).Trim();
        return await Write(space, directory, from, root, cancellation) ?? (await git.Run(space, new GitCall { Directory = directory, Arguments = ["mktree"], Input = "" }, cancellation)).Trim();
    }

    // The folder with what is altered in it, or null when nothing is left there, which git keeps no folder for.
    private async Task<string?> Write(SuiteSpace space, string directory, string? tree, Node altered, CancellationToken cancellation)
    {
        Dictionary<string, (string Mode, string Object)> entries = new(StringComparer.Ordinal);

        if (tree is not null)
        {
            foreach (string entry in (await git.Run(space, new GitCall { Directory = directory, Arguments = ["ls-tree", "-z", tree] }, cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                int tab = entry.IndexOf('\t', StringComparison.Ordinal);
                string[] facts = entry[..tab].Split(' ');
                entries[entry[(tab + 1)..]] = (facts[0], facts[2]);
            }
        }

        foreach ((string name, Node inner) in altered.Folders)
        {
            string? kept = entries.TryGetValue(name, out (string Mode, string Object) there) && there.Mode == folderMode ? there.Object : null;
            string? written = await Write(space, directory, kept, inner, cancellation);

            if (written is not null)
            {
                entries[name] = (folderMode, written);
            }
            else if (kept is not null)
            {
                entries.Remove(name);
            }
        }

        foreach ((string name, (string Mode, string Object)? file) in altered.Files)
        {
            if (file is { } given)
            {
                entries[name] = given;
            }
            else if (!altered.Folders.ContainsKey(name))
            {
                entries.Remove(name);
            }
        }

        if (entries.Count == 0)
        {
            return null;
        }

        string listed = string.Concat(entries.Select(entry => $"{entry.Value.Mode} {(entry.Value.Mode == folderMode ? "tree" : entry.Value.Mode == "160000" ? "commit" : "blob")} {entry.Value.Object}\t{entry.Key}\0"));
        return (await git.Run(space, new GitCall { Directory = directory, Arguments = ["mktree", "-z"], Input = listed }, cancellation)).Trim();
    }

    private sealed class Node
    {
        public Dictionary<string, Node> Folders { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, (string Mode, string Object)?> Files { get; } = new(StringComparer.Ordinal);

        public void Put(ReadOnlySpan<string> path, (string Mode, string Object)? file)
        {
            if (path.Length == 1)
            {
                Files[path[0]] = file;
                return;
            }

            if (!Folders.TryGetValue(path[0], out Node? inner))
            {
                Folders[path[0]] = inner = new();
            }

            inner.Put(path[1..], file);
        }
    }
}
