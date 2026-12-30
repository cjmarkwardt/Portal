namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Makes states of a product in its repository alone, through an index of its own and no working copy, treating large
/// files and ignored files as a working copy would.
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

    /// <summary>Writes the files of a state, large ones whole, into an empty folder of the suite's machine.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="commit">The state.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are written.</returns>
    Task Checkout(SuiteSpace space, string productId, string commit, string folder, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
internal sealed class TreeWriter(IGit git, ILfs lfs) : ITreeWriter
{
    /// <inheritdoc />
    public async Task<string> Write(SuiteSpace space, string productId, TreeEdit edit, CancellationToken cancellation = default)
    {
        string repository = space.Repository(productId);
        string name = $"tree-{Guid.NewGuid():N}";
        string folder = $"{space.Root}/index/{name}";
        string index = $"{folder}.index";
        Dictionary<string, string> environment = new() { ["GIT_INDEX_FILE"] = index };

        GitCall Call(IReadOnlyList<string> arguments, string? input = null)
            => new() { Directory = repository, WorkTree = folder, Arguments = arguments, Input = input, Environment = environment, LfsStorage = $"{repository}/lfs" };

        await space.Machine.Shell("mkdir -p \"$1\"", [folder], cancellation);

        try
        {
            await git.Run(space, Call(["read-tree", edit.From]), cancellation);

            if (edit.Deleted.Count > 0)
            {
                await git.Run(space, Call(["update-index", "--force-remove", "-z", "--stdin"], List(edit.Deleted.Select(path => path.AsRelativePath()))), cancellation);
            }

            if (edit.Files.Count > 0)
            {
                await Stage(space, edit.Files, folder, Call, cancellation);
            }

            if (edit.Entries.Count > 0)
            {
                string entries = List(edit.Entries.Select(entry => $"{entry.Mode} {entry.Blob}\t{entry.Path}"));
                await git.Run(space, Call(["update-index", "--add", "--replace", "-z", "--index-info"], entries), cancellation);
            }

            return (await git.Run(space, Call(["write-tree"]), cancellation)).Trim();
        }
        finally
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-rf", folder, index] }, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task Checkout(SuiteSpace space, string productId, string commit, string folder, CancellationToken cancellation = default)
    {
        string repository = space.Repository(productId);
        string index = $"{space.Root}/index/checkout-{Guid.NewGuid():N}.index";
        Dictionary<string, string> environment = new() { ["GIT_INDEX_FILE"] = index };
        await space.Machine.Shell("mkdir -p \"$1\" \"$2\"", [folder, $"{space.Root}/index"], cancellation);

        try
        {
            await git.Run(space, new GitCall { Directory = repository, WorkTree = folder, Arguments = ["read-tree", commit], Environment = environment }, cancellation);
            await git.Run(space, new GitCall { Directory = repository, WorkTree = folder, Arguments = ["checkout-index", "-a", "-f"], Environment = environment }, cancellation);
            await lfs.Materialize(space, productId, folder, cancellation);
        }
        finally
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", index] }, CancellationToken.None);
        }
    }

    private async Task Stage(SuiteSpace space, IReadOnlyList<TreeFile> files, string folder, Func<IReadOnlyList<string>, string?, GitCall> call, CancellationToken cancellation)
    {
        // What says which files are ignored and which are large is read from the files, so those of the state are there.
        string rules = await git.Run(space, call(["ls-files", "-s", "-z", "--", ":(glob)**/.gitattributes", ":(glob)**/.gitignore"], null), cancellation);
        List<string> present = [.. rules.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(entry => entry.StartsWith("100", StringComparison.Ordinal)).Select(entry => entry[(entry.IndexOf('\t', StringComparison.Ordinal) + 1)..])];

        if (present.Count > 0)
        {
            await git.Run(space, call(["checkout-index", "-f", "-z", "--stdin"], List(present)), cancellation);
        }

        List<string> paths = [];

        foreach (TreeFile file in files)
        {
            string path = file.Path.AsRelativePath();
            string target = $"{folder}/{path}";
            paths.Add(path);

            if (file.LinkTarget is { } link)
            {
                await space.Machine.Shell("mkdir -p \"${2%/*}\" && rm -rf \"$2\" && ln -s -- \"$1\" \"$2\"", [link, target], cancellation);
                continue;
            }

            if (!File.Exists(file.Source) || new FileInfo(file.Source).LinkTarget is not null)
            {
                throw new WorkerException($"The file {path} of the work is missing.");
            }

            await using FileStream content = File.OpenRead(file.Source);
            await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "mkdir -p \"${1%/*}\" && rm -rf \"$1\" && cat > \"$1\" && chmod \"$2\" \"$1\"", "sh", target, file.IsExecutable ? "755" : "644"], Input = content }, cancellation);
        }

        // Only files the state does not have yet can be ignored.
        CommandResult found = await git.Try(space, call(["check-ignore", "-z", "--stdin"], List(paths)), cancellation);

        if (found.ExitCode is not (0 or 1))
        {
            throw new WorkerException($"git check-ignore failed: {found.Tail}");
        }

        HashSet<string> ignored = [.. found.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)];
        List<string> added = [.. paths.Where(path => !ignored.Contains(path))];

        if (added.Count > 0)
        {
            await git.Run(space, call(["update-index", "--add", "--replace", "-z", "--stdin"], List(added)), cancellation);
        }
    }

    private string List(IEnumerable<string> items)
        => string.Concat(items.Select(item => item + "\0"));
}
