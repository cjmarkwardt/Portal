namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The server's changes, which are branches of their products' repositories and nothing else: it keeps no copies of
/// them, and makes their commits from the files sent back to it.
/// </summary>
internal interface IChangeBranches
{
    /// <summary>Records the commit a change starts from, as its branch.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="moves">Whether one recorded before is replaced, which one holding work of its own never is.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is recorded.</returns>
    Task Pin(SuiteSpace space, string changeId, string productId, string lineId, bool moves, CancellationToken cancellation = default);

    /// <summary>Brings a change with no file edits to its line's newest state.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="isBusy">Whether work is under way for it, which leaves it as it is.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Whether it was brought there.</returns>
    Task<bool> Move(SuiteSpace space, string changeId, string productId, string lineId, Func<bool> isBusy, CancellationToken cancellation = default);

    /// <summary>Gets a change's checkpoint as it is recorded.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The checkpoint, with no commit when nothing is recorded.</returns>
    Task<CheckpointResult> Checkpoint(SuiteSpace space, string changeId, string productId, string lineId, CancellationToken cancellation = default);

    /// <summary>Commits files sent back on a change's branch.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="work">What was written and deleted.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The checkpoint.</returns>
    Task<CheckpointResult> Apply(SuiteSpace space, ApplyWork work, CancellationToken cancellation = default);

    /// <summary>Makes a line, or a change, hold exactly the files of a folder, ignored ones left out.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What to import.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it does.</returns>
    Task Import(SuiteSpace space, ImportFolder request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="trees">Makes states.</param>
internal sealed class ChangeBranches(IGit git, IRepositoryStore repositories, ITreeWriter trees) : IChangeBranches
{
    /// <inheritdoc />
    public async Task Pin(SuiteSpace space, string changeId, string productId, string lineId, bool moves, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string branch = Branch(changeId);
        string? at = await repositories.Find(space, productId, branch, cancellation);

        if (at is not null)
        {
            // A commit some line has holds no work of the change's own.
            if (!moves || (await git.Run(space, Call(space, productId, ["for-each-ref", "--count=1", "--format=%(refname)", $"--contains={at}", "refs/heads/lines/"]), cancellation)).Trim().Length == 0)
            {
                return;
            }
        }

        await git.Run(space, Call(space, productId, ["update-ref", branch, await repositories.Head(space, productId, lineId, cancellation)]), cancellation);
    }

    /// <inheritdoc />
    public async Task<bool> Move(SuiteSpace space, string changeId, string productId, string lineId, Func<bool> isBusy, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);

        if (isBusy())
        {
            return false;
        }

        string branch = Branch(changeId);
        string line = await repositories.Head(space, productId, lineId, cancellation);

        if (await repositories.Find(space, productId, branch, cancellation) is { } at)
        {
            CommandResult shared = await git.Try(space, Call(space, productId, ["merge-base", at, line]), cancellation);

            if (!shared.IsSuccess || (await git.Try(space, Call(space, productId, ["diff", "--quiet", shared.Output.Trim(), at]), cancellation)).ExitCode != 0)
            {
                return false;
            }
        }

        await git.Run(space, Call(space, productId, ["update-ref", branch, line]), cancellation);
        await Forget(space, changeId, cancellation);
        return true;
    }

    /// <inheritdoc />
    public async Task<CheckpointResult> Checkpoint(SuiteSpace space, string changeId, string productId, string lineId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        await Forget(space, changeId, cancellation);
        return await repositories.Find(space, productId, Branch(changeId), cancellation) is { } commit
            ? await State(space, productId, lineId, commit, cancellation)
            : new CheckpointResult();
    }

    /// <inheritdoc />
    public async Task<CheckpointResult> Apply(SuiteSpace space, ApplyWork work, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string productId = work.Product.ProductId;
        string branch = Branch(work.ChangeId);
        string head = await repositories.Find(space, productId, branch, cancellation) ?? await repositories.Head(space, productId, work.Product.LineId, cancellation);
        // What was prepared for an update is of no use once the change has moved on.
        await Forget(space, work.ChangeId, cancellation);
        string tree = await trees.Write(space, productId, work.Edit(head), cancellation);

        if (tree != await Tree(space, productId, head, cancellation))
        {
            head = (await git.Run(space, Call(space, productId, ["commit-tree", tree, "-p", head, "-F", "-"]).Signed(work.Title, work.Credits), cancellation)).Trim();
        }

        await git.Run(space, Call(space, productId, ["update-ref", branch, head]), cancellation);
        return await State(space, productId, work.Product.LineId, head, cancellation);
    }

    /// <inheritdoc />
    public async Task Import(SuiteSpace space, ImportFolder request, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string head = await repositories.Head(space, request.ProductId, request.LineId, cancellation);
        List<TreeFile> files = [];
        Read(new DirectoryInfo(request.Folder), "", files);
        HashSet<string> present = [.. files.Select(file => file.Path)];
        string tracked = await git.Run(space, Call(space, request.ProductId, ["ls-tree", "-r", "-z", "--name-only", head]), cancellation);
        TreeEdit edit = new() { From = head, Deleted = [.. tracked.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(path => !present.Contains(path))], Files = files };
        string tree = await trees.Write(space, request.ProductId, edit, cancellation);
        string commit = tree == await Tree(space, request.ProductId, head, cancellation)
            ? head
            : (await git.Run(space, Call(space, request.ProductId, ["commit-tree", tree, "-p", head, "-F", "-"]).Signed("Import", []), cancellation)).Trim();

        if (request.ChangeId is { } change)
        {
            await git.Run(space, Call(space, request.ProductId, ["update-ref", Branch(change), commit]), cancellation);
            await Forget(space, change, cancellation);
        }
        else if (!await repositories.Advance(space, request.ProductId, request.LineId, commit, head, cancellation))
        {
            throw new WorkerException("The line changed while it was imported.");
        }
    }

    private Task Forget(SuiteSpace space, string changeId, CancellationToken cancellation)
        => space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", space.Update(changeId)] }, cancellation);

    private void Read(DirectoryInfo folder, string prefix, List<TreeFile> files)
    {
        foreach (FileSystemInfo item in folder.EnumerateFileSystemInfos().Where(item => !item.Name.Equals(".git", StringComparison.OrdinalIgnoreCase)))
        {
            string path = prefix + item.Name;

            if (item.LinkTarget is { } link)
            {
                files.Add(new TreeFile { Path = path, LinkTarget = link });
            }
            else if (item is DirectoryInfo inner)
            {
                Read(inner, path + "/", files);
            }
            else
            {
                files.Add(new TreeFile { Path = path, Source = item.FullName, IsExecutable = OperatingSystem.IsLinux() && item.UnixFileMode.HasFlag(UnixFileMode.UserExecute) });
            }
        }
    }

    private async Task<CheckpointResult> State(SuiteSpace space, string productId, string lineId, string commit, CancellationToken cancellation)
    {
        string line = await repositories.Head(space, productId, lineId, cancellation);
        CommandResult common = await git.Try(space, Call(space, productId, ["merge-base", commit, line]), cancellation);
        bool altered = common.IsSuccess && !(await git.Try(space, Call(space, productId, ["diff", "--quiet", common.Output.Trim(), commit]), cancellation)).IsSuccess;
        return new CheckpointResult { Commit = commit, HasChanges = altered };
    }

    private async Task<string> Tree(SuiteSpace space, string productId, string commit, CancellationToken cancellation)
        => (await git.Run(space, Call(space, productId, ["rev-parse", $"{commit}^{{tree}}"]), cancellation)).Trim();

    private GitCall Call(SuiteSpace space, string productId, IReadOnlyList<string> arguments)
        => new() { Directory = space.Repository(productId), Arguments = arguments };

    private string Branch(string changeId)
        => $"refs/heads/changes/{changeId.AsId()}";
}
