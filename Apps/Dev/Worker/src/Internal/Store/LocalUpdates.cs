namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Updates of changes whose AI work is done away from the server: the merge and its commit are made here, in the
/// repository alone, the resolving elsewhere.
/// </summary>
internal interface ILocalUpdates
{
    /// <summary>Merges the line into the change and keeps the result as a commit.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit and what the AI is to be told.</returns>
    Task<PreparedUpdate> Prepare(SuiteSpace space, PrepareUpdate request, CancellationToken cancellation = default);

    /// <summary>Takes in what was altered and commits the update.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What was altered.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The change's new commit.</returns>
    /// <exception cref="WorkerException">Nothing is prepared, or conflicts are left.</exception>
    Task<CheckpointResult> Apply(SuiteSpace space, ApplyUpdate request, CancellationToken cancellation = default);

    /// <summary>Takes in what was altered and moves the line to the merged result.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What was altered.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>How it ended.</returns>
    Task<MergeOutcome> Merge(SuiteSpace space, ApplyMerge request, CancellationToken cancellation = default);

    /// <summary>Leaves the change as it was, if an update of it is under way.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is.</returns>
    Task Abort(SuiteSpace space, string changeId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="trees">Makes states.</param>
/// <param name="pushes">Gives what was pushed.</param>
/// <param name="prompts">What the AI is told.</param>
internal sealed class LocalUpdates(IGit git, ILfs lfs, IRepositoryStore repositories, ITreeWriter trees, IPushStore pushes, IMergePrompts prompts) : ILocalUpdates
{
    /// <inheritdoc />
    public async Task<PreparedUpdate> Prepare(SuiteSpace space, PrepareUpdate request, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string productId = request.Product.ProductId;
        string changeId = request.ChangeId.AsId();
        string branch = $"refs/heads/changes/{changeId}";
        string line = await repositories.Head(space, productId, request.Product.LineId, cancellation);
        string? head = await repositories.Find(space, productId, branch, cancellation);

        if (head is null)
        {
            head = line;
            await git.Run(space, Call(space, productId, ["update-ref", branch, head]), cancellation);
        }

        // The attributes of the change say how its files merge, which without a working copy has to be said.
        CommandResult merged = await git.Try(space, Call(space, productId, [$"--attr-source={head}", "merge-tree", "--write-tree", "-z", "--no-messages", head, line]), cancellation);

        if (merged.ExitCode is not (0 or 1))
        {
            throw new WorkerException($"The line could not be merged: {merged.Tail}");
        }

        string[] output = merged.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        (List<string> conflicts, List<string> chosen, List<TreeEntry> entries) = await Conflicts(space, productId, output.Skip(1), cancellation);
        string tree = output[0].Trim();

        if (entries.Count > 0)
        {
            tree = await trees.Write(space, productId, new TreeEdit { From = tree, Entries = entries }, cancellation);
        }

        string prepared = (await git.Run(space, Call(space, productId, ["commit-tree", tree, "-p", head, "-F", "-"]).Signed("Update under way", request.Credits), cancellation)).Trim();
        await git.Run(space, Call(space, productId, ["update-ref", $"refs/updating/{changeId}", prepared]), cancellation);
        MergeState merge = new() { Head = head, Line = line, Prepared = prepared, Conflicts = conflicts, Chosen = chosen };

        await using MemoryStream record = new(JsonSerializer.SerializeToUtf8Bytes(merge, DevJson.Options));
        await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", "mkdir -p \"${1%/*}\" && cat > \"$1\"", "sh", space.Update(changeId)], Input = record }, cancellation);
        return new() { Commit = prepared, Prompt = prompts.Compose(!request.IsMerge, request.MayReject, request.Product.Name, merge, request.Prompt) };
    }

    /// <inheritdoc />
    public async Task<CheckpointResult> Apply(SuiteSpace space, ApplyUpdate request, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        ApplyWork work = request.Work;
        string productId = work.Product.ProductId;
        MergeState merge = await Read(space, work.ChangeId, cancellation) ?? throw new WorkerException("The update is no longer prepared.");

        try
        {
            string tree = await Tree(space, productId, work, merge, cancellation);
            IReadOnlyList<string> left = await Unresolved(space, productId, tree, merge, cancellation);

            if (left.Count > 0)
            {
                throw new WorkerException($"Conflicts were left unresolved in {string.Join(", ", left)}.");
            }

            string commit = await Commit(space, productId, tree, merge, [merge.Head, merge.Line], work, cancellation);
            CommandResult taken = await git.Try(space, Call(space, productId, ["update-ref", $"refs/heads/changes/{work.ChangeId.AsId()}", commit, merge.Head]), cancellation);
            return taken.IsSuccess ? await Joined(space, productId, merge, commit, cancellation) : throw new WorkerException("The update is no longer prepared.");
        }
        finally
        {
            await Abort(space, work.ChangeId, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task<MergeOutcome> Merge(SuiteSpace space, ApplyMerge request, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        ApplyWork work = request.Work;
        string productId = work.Product.ProductId;

        if (await Read(space, work.ChangeId, cancellation) is not { } merge)
        {
            return new() { Problem = "The merge was no longer prepared." };
        }

        try
        {
            string tree = await Tree(space, productId, work, merge, cancellation);
            IReadOnlyList<string> left = await Unresolved(space, productId, tree, merge, cancellation);

            if (left.Count > 0)
            {
                return new() { Problem = $"Conflicts were left unresolved in {string.Join(", ", left)}." };
            }

            IReadOnlyList<ChangedFile> altered = await Altered(space, productId, merge.Prepared, tree, cancellation);
            // One commit on the line, whatever the change's own history was.
            string commit = await Commit(space, productId, tree, merge, [merge.Line], work, cancellation);

            if (!await repositories.Advance(space, productId, work.Product.LineId, commit, merge.Line, cancellation))
            {
                return new() { Problem = "The line changed while it was merged." };
            }

            await repositories.Mark(space, productId, work.ChangeId, commit, cancellation);
            await git.Run(space, Call(space, productId, ["update-ref", $"refs/heads/changes/{work.ChangeId.AsId()}", commit]), cancellation);
            await repositories.Drop(space, work.ChangeId, true, cancellation);
            CheckpointResult landed = await Joined(space, productId, merge, commit, cancellation);
            return new() { Commit = landed.Commit, HasChanges = landed.HasChanges, Altered = altered };
        }
        finally
        {
            await Abort(space, work.ChangeId, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public Task Abort(SuiteSpace space, string changeId, CancellationToken cancellation = default)
        => repositories.Drop(space, changeId, false, cancellation);

    private async Task<string> Tree(SuiteSpace space, string productId, ApplyWork work, MergeState merge, CancellationToken cancellation)
        => work.Commit is null ? (await git.Run(space, Call(space, productId, ["rev-parse", "--verify", $"{merge.Prepared}^{{tree}}"]), cancellation)).Trim()
            : await repositories.Find(space, productId, $"{work.Commit.AsId()}^1", cancellation) == merge.Prepared ? await pushes.Tree(space, productId, work.Commit, merge.Prepared, cancellation)
            : throw new WorkerException("The work sent is of another merge.");

    private async Task<MergeState?> Read(SuiteSpace space, string changeId, CancellationToken cancellation)
    {
        CommandResult kept = await space.Machine.Run(new MachineCommand { Arguments = ["cat", space.Update(changeId)] }, cancellation);
        return kept.IsSuccess ? JsonSerializer.Deserialize<MergeState>(kept.Output, DevJson.Options) : null;
    }

    // What git could not put together, and what of it cannot be merged at all, only chosen between.
    private async Task<(List<string> Conflicts, List<string> Chosen, List<TreeEntry> Entries)> Conflicts(SuiteSpace space, string productId, IEnumerable<string> unmerged, CancellationToken cancellation)
    {
        Dictionary<string, Dictionary<int, (string Mode, string Blob)>> stages = [];

        foreach (string entry in unmerged)
        {
            int tab = entry.IndexOf('\t', StringComparison.Ordinal);
            string[] parts = entry[..tab].Split(' ');
            string path = entry[(tab + 1)..];
            stages.TryAdd(path, []);
            stages[path][int.Parse(parts[2], CultureInfo.InvariantCulture)] = (parts[0], parts[1]);
        }

        List<string> chosen = [];
        List<TreeEntry> entries = [];

        foreach ((string path, Dictionary<int, (string Mode, string Blob)> versions) in stages)
        {
            if (versions.TryGetValue(2, out (string Mode, string Blob) ours) && versions.TryGetValue(3, out (string Mode, string Blob) theirs)
                && (await IsChosen(space, productId, ours.Blob, cancellation) || await IsChosen(space, productId, theirs.Blob, cancellation)))
            {
                entries.Add(new TreeEntry { Path = path, Mode = ours.Mode, Blob = ours.Blob });
                entries.Add(new TreeEntry { Path = $"{path}.from-line", Mode = theirs.Mode, Blob = theirs.Blob });
                chosen.Add(path);
            }
        }

        return ([.. stages.Keys], chosen, entries);
    }

    // A file Git LFS keeps, or one git takes for binary.
    private async Task<bool> IsChosen(SuiteSpace space, string productId, string blob, CancellationToken cancellation)
    {
        string repository = space.Repository(productId);
        long size = long.Parse((await git.Run(space, Call(space, productId, ["cat-file", "-s", blob]), cancellation)).Trim(), CultureInfo.InvariantCulture);

        if (size < 1024 && lfs.Pointer(await git.Run(space, Call(space, productId, ["cat-file", "blob", blob]), cancellation)) is not null)
        {
            return true;
        }

        string binary = await space.Machine.Shell("[ \"$(git --git-dir=\"$1\" cat-file blob \"$2\" | head -c 8000 | tr -d '\\0' | wc -c)\" = \"$(git --git-dir=\"$1\" cat-file blob \"$2\" | head -c 8000 | wc -c)\" ] || echo binary", [repository, blob], cancellation);
        return binary.Length > 0;
    }

    private async Task<IReadOnlyList<string>> Unresolved(SuiteSpace space, string productId, string tree, MergeState merge, CancellationToken cancellation)
    {
        List<string> paths = [.. merge.Conflicts.Except(merge.Chosen)];

        if (paths.Count == 0)
        {
            return [];
        }

        // Exits with 1 when no file has both.
        CommandResult result = await git.Try(space, Call(space, productId, ["--literal-pathspecs", "grep", "--all-match", "-a", "-l", "-z", "-e", "^<<<<<<< ", "-e", "^>>>>>>> ", tree, "--", .. paths]), cancellation);
        return result.ExitCode is 0 or 1
            ? [.. result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(found => found[(tree.Length + 1)..])]
            : throw new WorkerException($"git grep failed: {result.Tail}");
    }

    private async Task<IReadOnlyList<ChangedFile>> Altered(SuiteSpace space, string productId, string prepared, string tree, CancellationToken cancellation)
    {
        string[] parts = (await git.Run(space, Call(space, productId, ["diff-tree", "-r", "--no-renames", "--name-status", "-z", $"{prepared}^{{tree}}", tree]), cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        List<ChangedFile> altered = [];

        for (int index = 0; index + 1 < parts.Length && altered.Count < 200; index += 2)
        {
            altered.Add(new() { Path = parts[index + 1], Status = parts[index] switch { "A" => "added", "D" => "deleted", _ => "modified" } });
        }

        return altered;
    }

    // Commits what the merge came to, without the other versions of the files that were only chosen between.
    private async Task<string> Commit(SuiteSpace space, string productId, string tree, MergeState merge, IReadOnlyList<string> parents, ApplyWork work, CancellationToken cancellation)
    {
        if (merge.Chosen.Count > 0)
        {
            tree = await trees.Write(space, productId, new TreeEdit { From = tree, Deleted = [.. merge.Chosen.Select(path => $"{path}.from-line")] }, cancellation);
        }

        return (await git.Run(space, Call(space, productId, ["commit-tree", tree, .. parents.SelectMany(parent => (string[])["-p", parent]), "-F", "-"]).Signed(work.Title, work.Credits), cancellation)).Trim();
    }

    private async Task<CheckpointResult> Joined(SuiteSpace space, string productId, MergeState merge, string commit, CancellationToken cancellation)
    {
        bool altered = !(await git.Try(space, Call(space, productId, ["diff", "--quiet", merge.Line, commit]), cancellation)).IsSuccess;
        return new CheckpointResult { Commit = commit, HasChanges = altered };
    }

    private GitCall Call(SuiteSpace space, string productId, IReadOnlyList<string> arguments)
        => new() { Directory = space.Repository(productId), Arguments = arguments };
}
