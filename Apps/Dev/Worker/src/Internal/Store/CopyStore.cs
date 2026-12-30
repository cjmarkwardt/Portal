namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The copies changes are worked on in, their git metadata kept outside them, and the shared copies of states that are only read.
/// </summary>
internal interface ICopyStore
{
    /// <summary>Gets the shared copy of a state, made when it is not there. Nothing may write to it.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="commit">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Its folder.</returns>
    Task<string> Shared(SuiteSpace space, string productId, string commit, CancellationToken cancellation = default);

    /// <summary>Gets a change's copy, made from the change's own branch or else from its line when it is not there.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="product">The product, with the change's line.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The copy.</returns>
    Task<ChangeCopy> Ensure(SuiteSpace space, string changeId, ProductSource product, CancellationToken cancellation = default);

    /// <summary>Records the commit a change starts from, as its branch, unless it has a copy.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="moves">Whether one recorded before is replaced.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is recorded.</returns>
    Task Pin(SuiteSpace space, string changeId, string productId, string lineId, bool moves, CancellationToken cancellation = default);

    /// <summary>Brings a change with no file edits to its line's newest state, its copy too.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line.</param>
    /// <param name="isBusy">Whether work is under way for it, which leaves it as it is.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Whether it was brought there.</returns>
    Task<bool> Move(SuiteSpace space, string changeId, string productId, string lineId, Func<bool> isBusy, CancellationToken cancellation = default);

    /// <summary>Gets a change's copy, when there is one.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The copy, or null.</returns>
    Task<ChangeCopy?> Find(SuiteSpace space, string changeId, CancellationToken cancellation = default);

    /// <summary>Commits a copy as it is.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="title">The message.</param>
    /// <param name="credits">Who is credited, the first as the author.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The checkpoint.</returns>
    Task<CheckpointResult> Checkpoint(SuiteSpace space, ChangeCopy copy, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default);

    /// <summary>Keeps a copy's files as they are, unfinished merge included, as a commit beside the change's own.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="credits">Who has a part in it.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit, which the product's repository has.</returns>
    Task<string> Snapshot(SuiteSpace space, ChangeCopy copy, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default);

    /// <summary>
    /// Keeps a copy's files as they are in a commit of their own, without touching the copy, so work in it goes on.
    /// </summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit, which the product's repository has.</returns>
    Task<string> Look(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation = default);

    /// <summary>Undoes a merge that was begun and not finished, if there is one.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the copy is as it was.</returns>
    Task Abort(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation = default);

    /// <summary>Commits the copy and merges the newest state of its line into it, without committing the merge.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="title">The message of the checkpoint.</param>
    /// <param name="credits">Who is credited.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The merge.</returns>
    Task<MergeState> Merge(SuiteSpace space, ChangeCopy copy, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default);

    /// <summary>What differs in a copy from a commit of it, such as what was altered since a merge was prepared.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="commit">The commit to compare with.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The files, without their differences.</returns>
    Task<IReadOnlyList<ChangedFile>> Altered(SuiteSpace space, ChangeCopy copy, string commit, CancellationToken cancellation = default);

    /// <summary>Gets the conflicts that are still marked in the copy.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="merge">The merge.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Their paths.</returns>
    Task<IReadOnlyList<string>> Unresolved(SuiteSpace space, ChangeCopy copy, MergeState merge, CancellationToken cancellation = default);

    /// <summary>Commits the merge and moves the line to it.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="merge">The merge.</param>
    /// <param name="title">The message.</param>
    /// <param name="credits">Who is credited.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The merged commit and whether it altered the line, or null when the line moved meanwhile, the merge then undone.</returns>
    Task<CheckpointResult?> Land(SuiteSpace space, ChangeCopy copy, MergeState merge, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default);

    /// <summary>Commits the merge on the change alone, leaving its line where it is.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="merge">The merge.</param>
    /// <param name="title">The message.</param>
    /// <param name="credits">Who is credited.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit and whether the change still differs from its line.</returns>
    Task<CheckpointResult> Take(SuiteSpace space, ChangeCopy copy, MergeState merge, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default);

    /// <summary>Makes the product's folder of a copy hold exactly the files of a folder of this computer.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="folder">The folder of this computer.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it does.</returns>
    Task Replace(SuiteSpace space, ChangeCopy copy, string folder, CancellationToken cancellation = default);

    /// <summary>Writes and deletes files of a copy.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="work">What to write and delete.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is done.</returns>
    Task Apply(SuiteSpace space, ChangeCopy copy, ApplyWork work, CancellationToken cancellation = default);

    /// <summary>Makes a change's branch and copy start over at its line, keeping the copy's files.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it has.</returns>
    Task Restart(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation = default);

    /// <summary>Deletes a change's copy, and its branch unless it was merged, since what a merged change altered is still shown.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task Delete(SuiteSpace space, string changeId, CancellationToken cancellation = default);

    /// <summary>Keeps the files of a merged change's copy, ignored ones included, for the next change of its line to start from.</summary>
    /// <remarks>A name to keep them under keeps a copy the worker does not know as merged, as on a runner.</remarks>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="keptAs">The name to keep them under, or null for its line's.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task.</returns>
    Task Retire(SuiteSpace space, string changeId, string? keptAs, CancellationToken cancellation = default);

    /// <summary>Removes a change's copy, keeping its branch, unless work is under way or the copy holds edits no commit does.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="isBusy">Whether work on the change is under way.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>Whether no copy of the change is left.</returns>
    Task<bool> Free(SuiteSpace space, string changeId, Func<bool> isBusy, CancellationToken cancellation = default);

    /// <summary>Deletes a product's repository, the copies of its changes and its shared copies.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The changes whose copies were deleted.</returns>
    Task<IReadOnlyList<string>> DeleteProduct(SuiteSpace space, string productId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="host">This computer.</param>
internal sealed class CopyStore(IGit git, ILfs lfs, IRepositoryStore repositories, IMachine host) : ICopyStore
{
    // Run with the incoming and the kept folder, the versioned files' names of the latter on input.
    private readonly string removeGone = """
        xargs -0 -r sh -c 'into=$1; shift; for file; do if [ ! -e "$0/$file" ] && [ ! -L "$0/$file" ]; then rm -f -- "$into/$file"; fi; done' "$1" "$2"
        """;

    // A link on the way to a file must not take it elsewhere, so it goes first.
    private readonly string writeDiffering = """
        cd "$1" && find . \( -type f -o -type l \) -exec sh -c '
        for file; do
            path=${file#./}
            current=$0
            rest=$path
            while :; do
                part=${rest%%/*}
                current=$current/$part
                if [ -L "$current" ]; then rm -f -- "$current"; fi
                if [ "$rest" = "$part" ]; then break; fi
                if [ -e "$current" ] && [ ! -d "$current" ]; then rm -f -- "$current"; fi
                rest=${rest#*/}
            done
            target=$0/$path
            if [ -d "$target" ]; then rm -rf -- "$target"; fi
            mkdir -p -- "${target%/*}"
            if [ -L "$file" ]; then cp -P -- "$file" "$target"; continue; fi
            if [ -f "$target" ] && cmp -s -- "$file" "$target"; then
                if [ -x "$file" ]; then chmod u+x "$target"; else chmod a-x "$target"; fi
                continue
            fi
            cp --remove-destination --preserve=mode -- "$file" "$target"
        done' "$2" {} +
        """;

    /// <inheritdoc />
    public async Task<string> Shared(SuiteSpace space, string productId, string commit, CancellationToken cancellation = default)
    {
        string folder = $"{space.Root}/shared/{productId.AsId()}";
        string target = $"{folder}/{commit.AsId()}";

        if ((await space.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "[ -d \"$1\" ] && touch \"$1\"", "sh", target] }, cancellation)).IsSuccess)
        {
            return target;
        }

        string name = Guid.NewGuid().ToString("N");
        string temporary = $"{folder}/.{name}";
        Dictionary<string, string> environment = new() { ["GIT_INDEX_FILE"] = $"{space.Root}/index/{name}" };
        string repository = space.Repository(productId);
        await space.Machine.Shell("mkdir -p \"$1\" \"$2\"", [temporary, $"{space.Root}/index"], cancellation);

        try
        {
            await git.Run(space, new GitCall { Directory = repository, WorkTree = temporary, Arguments = ["read-tree", commit], Environment = environment }, cancellation);
            await git.Run(space, new GitCall { Directory = repository, WorkTree = temporary, Arguments = ["checkout-index", "-a", "-f"], Environment = environment }, cancellation);
            await lfs.Materialize(space, productId, temporary, cancellation);
            await space.Machine.Shell("mv -T \"$1\" \"$2\" 2>/dev/null || [ -d \"$2\" ]; find \"$3\" -mindepth 1 -maxdepth 1 -mtime +3 ! -path \"$2\" -exec rm -rf {} +", [temporary, target, folder], cancellation);
        }
        finally
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-rf", temporary, $"{space.Root}/index/{name}"] }, CancellationToken.None);
        }

        return target;
    }

    /// <inheritdoc />
    public async Task<ChangeCopy?> Find(SuiteSpace space, string changeId, CancellationToken cancellation = default)
    {
        CommandResult result = await space.Machine.Run(new MachineCommand { Arguments = ["cat", $"{space.Metadata(changeId)}/dev-change"] }, cancellation);
        return result.IsSuccess && result.Output.Split('\n') is [string product, string name, string line, ..]
            ? new ChangeCopy { ChangeId = changeId, ProductId = product, Name = name, LineId = line, Root = space.Copy(changeId) }
            : null;
    }

    /// <inheritdoc />
    public async Task<ChangeCopy> Ensure(SuiteSpace space, string changeId, ProductSource product, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        ChangeCopy wanted = new() { ChangeId = changeId, ProductId = product.ProductId, Name = product.Name.AsName(), LineId = product.LineId, Root = space.Copy(changeId) };

        if (await Find(space, changeId, cancellation) is { } existing)
        {
            // Which copy went unused longest is told by this.
            await space.Machine.Shell("touch -c \"$1\"", [space.Metadata(changeId)], cancellation);

            if (existing.Name != wanted.Name || existing.LineId != wanted.LineId)
            {
                await space.Machine.Shell("[ \"$1\" = \"$2\" ] || mv -T \"$1\" \"$2\"", [existing.Folder, wanted.Folder], cancellation);
                await Describe(space, wanted, cancellation);
            }

            return wanted;
        }

        await lfs.Prepare(space, cancellation);
        string repository = space.Repository(product.ProductId);
        string start = await repositories.Find(space, product.ProductId, $"refs/heads/changes/{changeId.AsId()}", cancellation) ?? await repositories.Head(space, product.ProductId, product.LineId, cancellation);
        string metadata = space.Metadata(changeId);
        await space.Machine.Shell("rm -rf \"$1\" \"$2\" && git init --bare --quiet --initial-branch=change \"$1\" && echo \"../../../repos/$3.git/objects\" > \"$1/objects/info/alternates\" && git --git-dir=\"$1\" config core.bare false && mkdir -p \"$2\"", [metadata, wanted.Root, product.ProductId], cancellation);
        await git.Run(space, new GitCall { Directory = metadata, Arguments = ["update-ref", "refs/heads/change", start] }, cancellation);

        if (!await Clone(space, wanted, start, product.CarriedFrom, cancellation))
        {
            await git.Run(space, new GitCall { Directory = metadata, WorkTree = wanted.Root, Arguments = ["read-tree", start] }, cancellation);
            string shared = await Shared(space, product.ProductId, start, cancellation);
            await space.Machine.Shell("cp -a --reflink=auto \"$1\" \"$2\"", [shared, wanted.Folder], cancellation);
        }

        await git.Run(space, new GitCall { Directory = repository, Arguments = ["update-ref", $"refs/heads/changes/{changeId}", start] }, cancellation);
        await Describe(space, wanted, cancellation);
        return wanted;
    }

    /// <inheritdoc />
    public async Task Pin(SuiteSpace space, string changeId, string productId, string lineId, bool moves, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string branch = $"refs/heads/changes/{changeId.AsId()}";

        if (await Find(space, changeId, cancellation) is null && (moves || await repositories.Find(space, productId, branch, cancellation) is null))
        {
            string line = await repositories.Head(space, productId, lineId, cancellation);
            await git.Run(space, new GitCall { Directory = space.Repository(productId), Arguments = ["update-ref", branch, line] }, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<bool> Move(SuiteSpace space, string changeId, string productId, string lineId, Func<bool> isBusy, CancellationToken cancellation = default)
    {
        // Work started from here on waits for the lock before it takes the copy.
        using IDisposable held = await space.Lock(cancellation);

        if (isBusy())
        {
            return false;
        }

        string line = await repositories.Head(space, productId, lineId, cancellation);

        if (await Find(space, changeId, cancellation) is not { } copy)
        {
            string branch = $"refs/heads/changes/{changeId.AsId()}";
            string repository = space.Repository(productId);

            if (await repositories.Find(space, productId, branch, cancellation) is { } at)
            {
                CommandResult shared = await git.Try(space, new GitCall { Directory = repository, Arguments = ["merge-base", at, line] }, cancellation);

                if (!shared.IsSuccess || (await git.Try(space, new GitCall { Directory = repository, Arguments = ["diff", "--quiet", shared.Output.Trim(), at] }, cancellation)).ExitCode != 0)
                {
                    return false;
                }
            }

            await git.Run(space, new GitCall { Directory = repository, Arguments = ["update-ref", branch, line] }, cancellation);
            return true;
        }

        await lfs.Prepare(space, cancellation);
        CommandResult marker = await space.Machine.Run(new MachineCommand { Arguments = ["cat", $"{space.Metadata(changeId)}/dev-merging"] }, cancellation);

        if (marker.IsSuccess)
        {
            await Undo(space, copy, marker.Output.Trim(), cancellation);
        }

        // Edits that were never committed, as after a pause, count like committed ones.
        await Stage(space, copy, cancellation);
        string tree = (await git.Run(space, Work(space, copy, ["write-tree"]), cancellation)).Trim();
        string head = (await git.Run(space, Work(space, copy, ["rev-parse", "refs/heads/change"]), cancellation)).Trim();
        CommandResult common = await git.Try(space, Work(space, copy, ["merge-base", head, line]), cancellation);

        if (!common.IsSuccess || tree != (await git.Run(space, Work(space, copy, ["rev-parse", $"{common.Output.Trim()}^{{tree}}"]), cancellation)).Trim())
        {
            return false;
        }

        // Files git ignores, such as what was built, stay.
        await git.Run(space, Work(space, copy, ["read-tree", "--reset", "-u", line]), cancellation);
        await git.Run(space, Work(space, copy, ["update-ref", "refs/heads/change", line]), cancellation);
        await Publish(space, copy, cancellation);
        await lfs.Materialize(space, copy.ProductId, copy.Folder, cancellation);
        await git.Try(space, Work(space, copy, ["update-index", "-q", "--refresh"]), cancellation);
        return true;
    }

    /// <inheritdoc />
    public async Task<CheckpointResult> Checkpoint(SuiteSpace space, ChangeCopy copy, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default)
    {
        await Abort(space, copy, cancellation);
        using IDisposable held = await space.Lock(cancellation);
        return await Commit(space, copy, title, credits, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> Snapshot(SuiteSpace space, ChangeCopy copy, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        await Stage(space, copy, cancellation);
        string tree = (await git.Run(space, Work(space, copy, ["write-tree"]), cancellation)).Trim();
        string head = (await git.Run(space, Work(space, copy, ["rev-parse", "refs/heads/change"]), cancellation)).Trim();
        string commit = (await git.Run(space, Signed(space, copy, ["commit-tree", tree, "-p", head, "-F", "-"], "Update under way", credits), cancellation)).Trim();
        string kept = $"refs/updating/{copy.ChangeId}";
        await git.Run(space, Work(space, copy, ["update-ref", kept, commit]), cancellation);
        await git.Run(space, new GitCall { Directory = space.Repository(copy.ProductId), Arguments = ["fetch", "--quiet", "--no-tags", "--no-write-fetch-head", space.Metadata(copy.ChangeId), $"+{kept}:{kept}"] }, cancellation);
        return commit;
    }

    /// <inheritdoc />
    public async Task<string> Look(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string metadata = space.Metadata(copy.ChangeId);
        string index = $"{metadata}/dev-looking";
        await space.Machine.Shell("cp -p \"$1\" \"$2\" 2>/dev/null || true", [$"{metadata}/index", index], cancellation);
        Dictionary<string, string> aside = new() { ["GIT_INDEX_FILE"] = index };
        await git.Run(space, Work(space, copy, ["add", "-A", "--", "."]) with { Environment = aside }, cancellation);
        string tree = (await git.Run(space, Work(space, copy, ["write-tree"]) with { Environment = aside }, cancellation)).Trim();
        string head = (await git.Run(space, Work(space, copy, ["rev-parse", "refs/heads/change"]), cancellation)).Trim();
        GitCall signed = Signed(space, copy, ["commit-tree", tree, "-p", head, "-F", "-"], "Work under way", []);
        string commit = (await git.Run(space, signed, cancellation)).Trim();
        string kept = $"refs/looking/{copy.ChangeId}";
        await git.Run(space, Work(space, copy, ["update-ref", kept, commit]), cancellation);
        await git.Run(space, new GitCall { Directory = space.Repository(copy.ProductId), Arguments = ["fetch", "--quiet", "--no-tags", "--no-write-fetch-head", metadata, $"+{kept}:{kept}"] }, cancellation);
        return commit;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ChangedFile>> Altered(SuiteSpace space, ChangeCopy copy, string commit, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        await Stage(space, copy, cancellation);
        string[] parts = (await git.Run(space, Work(space, copy, ["diff", "--cached", "--no-renames", "--name-status", "-z", commit]), cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        List<ChangedFile> altered = [];
        for (int index = 0; index + 1 < parts.Length && altered.Count < 200; index += 2)
        {
            altered.Add(new() { Path = parts[index + 1], Status = parts[index] switch { "A" => "added", "D" => "deleted", _ => "modified" } });
        }

        return altered;
    }

    /// <inheritdoc />
    public async Task Abort(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        CommandResult marker = await space.Machine.Run(new MachineCommand { Arguments = ["cat", $"{space.Metadata(copy.ChangeId)}/dev-merging"] }, cancellation);

        if (marker.IsSuccess)
        {
            await Undo(space, copy, marker.Output.Trim(), cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<MergeState> Merge(SuiteSpace space, ChangeCopy copy, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default)
    {
        await Abort(space, copy, cancellation);
        using IDisposable held = await space.Lock(cancellation);
        string head = (await Commit(space, copy, title, credits, cancellation)).Commit!;
        string line = await repositories.Head(space, copy.ProductId, copy.LineId, cancellation);
        string metadata = space.Metadata(copy.ChangeId);
        await space.Machine.Shell("printf '%s' \"$2\" > \"$1/dev-merging\"", [metadata, head], cancellation);
        CommandResult result = await git.Try(space, Work(space, copy, ["merge", "--no-commit", "--no-ff", line]), cancellation);

        if (result.ExitCode is not (0 or 1))
        {
            throw new WorkerException($"The line could not be merged: {result.Tail}");
        }

        List<string> conflicts = [];
        List<string> chosen = [];
        Dictionary<string, Dictionary<int, string>> stages = [];

        foreach (string entry in (await git.Run(space, Work(space, copy, ["ls-files", "-u", "-z"]), cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            int tab = entry.IndexOf('\t', StringComparison.Ordinal);
            string[] parts = entry[..tab].Split(' ');
            string path = entry[(tab + 1)..];
            stages.TryAdd(path, []);
            stages[path][int.Parse(parts[2], CultureInfo.InvariantCulture)] = parts[1];
        }

        foreach ((string path, Dictionary<int, string> versions) in stages)
        {
            conflicts.Add(path);

            if (versions.TryGetValue(2, out string? ours) && versions.TryGetValue(3, out string? theirs) && (await IsChosen(space, metadata, ours, cancellation) || await IsChosen(space, metadata, theirs, cancellation)))
            {
                await Extract(space, copy.ProductId, metadata, theirs, $"{copy.Folder}/{path}.from-line", cancellation);
                await Extract(space, copy.ProductId, metadata, ours, $"{copy.Folder}/{path}", cancellation);
                chosen.Add(path);
            }
        }

        await lfs.Materialize(space, copy.ProductId, copy.Folder, cancellation);
        return new MergeState { Head = head, Line = line, Conflicts = conflicts, Chosen = chosen };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Unresolved(SuiteSpace space, ChangeCopy copy, MergeState merge, CancellationToken cancellation = default)
    {
        List<string> paths = [.. merge.Conflicts.Except(merge.Chosen)];

        if (paths.Count == 0)
        {
            return [];
        }

        CommandResult result = await space.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "cd \"$1\" || exit 2; shift; for file in \"$@\"; do if [ -f \"$file\" ] && grep -q '^<<<<<<< ' \"$file\" && grep -q '^>>>>>>> ' \"$file\"; then printf '%s\\0' \"$file\"; fi; done", "sh", copy.Folder, .. paths] }, cancellation);
        return result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <inheritdoc />
    public async Task<CheckpointResult?> Land(SuiteSpace space, ChangeCopy copy, MergeState merge, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        // One commit on the line, whatever the change's own history was.
        string commit = await Join(space, copy, merge, [merge.Line], title, credits, cancellation);

        if (!await repositories.Advance(space, copy.ProductId, copy.LineId, commit, merge.Line, cancellation))
        {
            await Undo(space, copy, merge.Head, cancellation);
            return null;
        }

        await git.Run(space, new GitCall { Directory = space.Repository(copy.ProductId), Arguments = ["update-ref", $"refs/merged/{copy.ChangeId}", commit] }, cancellation);
        return await Joined(space, copy, merge, commit, cancellation);
    }

    /// <inheritdoc />
    public async Task<CheckpointResult> Take(SuiteSpace space, ChangeCopy copy, MergeState merge, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string commit = await Join(space, copy, merge, [merge.Head, merge.Line], title, credits, cancellation);
        return await Joined(space, copy, merge, commit, cancellation);
    }

    /// <inheritdoc />
    public async Task Replace(SuiteSpace space, ChangeCopy copy, string folder, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string incoming = $"{space.Root}/incoming/{Guid.NewGuid():N}";
        await space.Machine.Shell("mkdir -p \"$1\" \"$2\"", [incoming, copy.Folder], cancellation);

        try
        {
            await space.Machine.Push(host, folder, incoming, cancellation: cancellation);

            // Only files that differ are written and only versioned ones removed, so what was built stays and keeps its times.
            string versioned = await git.Run(space, Work(space, copy, ["ls-files", "-z", "-co", "--exclude-standard", "--", "."]), cancellation);
            await using MemoryStream list = new(Encoding.UTF8.GetBytes(versioned));
            await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", removeGone, "sh", incoming, copy.Folder], Input = list }, cancellation);
            await space.Machine.Shell(writeDiffering, [incoming, copy.Folder], cancellation);
        }
        finally
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-rf", incoming] }, CancellationToken.None);
        }
    }

    /// <inheritdoc />
    public async Task Apply(SuiteSpace space, ChangeCopy copy, ApplyWork work, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);

        // A link the AI made must not take a written file elsewhere, so whatever is a link on the way to it goes first.
        string unlink = "root=$1; path=$2; current=$root; IFS=/; for part in $path; do current=\"$current/$part\"; if [ -L \"$current\" ]; then rm -f \"$current\"; fi; done";

        foreach (string deleted in work.Deleted)
        {
            string path = deleted.AsRelativePath();
            await space.Machine.Shell($"set -f; {unlink}; rm -f \"$root/$path\"", [copy.Folder, path], cancellation);
        }

        foreach (SourceFile file in work.Changed.Where(file => file.Product.Length == 0 || file.Product == copy.Name || file.Product == work.Product.Name))
        {
            string path = file.Path.AsRelativePath();
            string source = Path.Combine(work.Folder, path);

            if (!File.Exists(source))
            {
                source = Path.Combine(work.Folder, file.Product, path);
            }

            if (!File.Exists(source) || new FileInfo(source).LinkTarget is not null)
            {
                throw new WorkerException($"The file {path} of the work is missing.");
            }

            await using FileStream content = File.OpenRead(source);
            await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", $"set -f; {unlink}; target=\"$root/$path\"; mkdir -p \"$(dirname \"$target\")\" && rm -f \"$target\" && cat > \"$target\" && chmod \"$3\" \"$target\"", "sh", copy.Folder, path, file.IsExecutable ? "755" : "644"], Input = content }, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Restart(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation = default)
    {
        await Abort(space, copy, cancellation);
        using IDisposable held = await space.Lock(cancellation);
        string line = await repositories.Head(space, copy.ProductId, copy.LineId, cancellation);
        await git.Run(space, Work(space, copy, ["update-ref", "refs/heads/change", line]), cancellation);
        await git.Run(space, Work(space, copy, ["read-tree", line]), cancellation);
    }

    /// <inheritdoc />
    public async Task Delete(SuiteSpace space, string changeId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        await space.Machine.Shell("chmod -R u+w \"$1\" 2>/dev/null; rm -rf \"$1\" \"$2\"; for repository in \"$3\"/repos/*.git; do [ -d \"$repository\" ] || continue; git --git-dir=\"$repository\" rev-parse --verify --quiet \"refs/merged/$4\" >/dev/null || git --git-dir=\"$repository\" update-ref -d \"refs/heads/changes/$4\" 2>/dev/null; done; true", [space.Copy(changeId), space.Metadata(changeId), space.Root, changeId], cancellation);
    }

    /// <inheritdoc />
    public async Task Retire(SuiteSpace space, string changeId, string? keptAs, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);

        if (await Find(space, changeId, cancellation) is not { } copy)
        {
            return;
        }

        string? commit = await repositories.Find(space, copy.ProductId, $"refs/merged/{changeId}", cancellation);

        if (keptAs is not null)
        {
            commit ??= (await git.Run(space, Work(space, copy, ["rev-parse", "refs/heads/change"]), cancellation)).Trim();
            // The files are only of use while the commit they were made at is there.
            await git.Run(space, new GitCall { Directory = space.Repository(copy.ProductId), Arguments = ["update-ref", $"refs/prepared/{keptAs.AsId()}", commit] }, cancellation);
        }

        if (commit is null)
        {
            return;
        }

        await space.Machine.Shell("mkdir -p \"${2%/*}\"; chmod -R u+w \"$2\" 2>/dev/null; rm -rf \"$2\" \"$2.commit\"; [ -d \"$1\" ] || exit 0; mv -T \"$1\" \"$2\" && printf '%s' \"$3\" > \"$2.commit\"", [copy.Folder, Prepared(space, copy.ProductId, keptAs ?? copy.LineId), commit], cancellation);
    }

    /// <inheritdoc />
    public async Task<bool> Free(SuiteSpace space, string changeId, Func<bool> isBusy, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);

        if (isBusy())
        {
            return false;
        }

        if (await Find(space, changeId, cancellation) is not { } copy)
        {
            return true;
        }

        if ((await space.Machine.Run(new MachineCommand { Arguments = ["cat", $"{space.Metadata(changeId)}/dev-merging"] }, cancellation)).IsSuccess)
        {
            return false;
        }

        CommandResult status = await git.Try(space, Work(space, copy, ["status", "--porcelain", "--untracked-files=normal"]), cancellation);

        if (!status.IsSuccess || status.Output.Trim().Length > 0)
        {
            return false;
        }

        await Publish(space, copy, cancellation);
        await space.Machine.Shell("chmod -R u+w \"$1\" 2>/dev/null; rm -rf \"$1\" \"$2\"", [space.Copy(changeId), space.Metadata(changeId)], cancellation);
        return true;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> DeleteProduct(SuiteSpace space, string productId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string output = await space.Machine.Shell("for file in \"$1\"/gits/*/dev-change; do [ -f \"$file\" ] && [ \"$(head -n1 \"$file\")\" = \"$2\" ] && basename \"$(dirname \"$file\")\"; done; true", [space.Root, productId.AsId()], cancellation);
        string[] changes = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string change in changes)
        {
            await space.Machine.Shell("chmod -R u+w \"$1\" 2>/dev/null; rm -rf \"$1\" \"$2\"", [space.Copy(change), space.Metadata(change)], cancellation);
        }

        await space.Machine.Shell("chmod -R u+w \"$2\" \"$4\" 2>/dev/null; rm -rf \"$1\" \"$2\" \"$3\" \"$4\"", [space.Repository(productId), $"{space.Root}/shared/{productId}", $"{space.Root}/imports/{productId}", $"{space.Root}/prepared/{productId}"], cancellation);
        return changes;
    }

    private string Prepared(SuiteSpace space, string productId, string name)
        => $"{space.Root}/prepared/{productId.AsId()}/{name.AsId()}";

    // Starts the copy from what the change last merged into the line left, so that what was built and imported carries over.
    private async Task<bool> Clone(SuiteSpace space, ChangeCopy copy, string start, string? carriedFrom, CancellationToken cancellation)
    {
        string prepared = Prepared(space, copy.ProductId, carriedFrom ?? copy.LineId);
        CommandResult commit = await space.Machine.Run(new MachineCommand { Arguments = ["cat", $"{prepared}.commit"] }, cancellation);

        if (!commit.IsSuccess)
        {
            return false;
        }

        try
        {
            await space.Machine.Shell("cp -a --reflink=auto \"$1\" \"$2\"", [prepared, copy.Folder], cancellation);
            await git.Run(space, Work(space, copy, ["read-tree", commit.Output.Trim()]), cancellation);

            // Git then writes only the files that differ.
            await git.Try(space, Work(space, copy, ["update-index", "-q", "--refresh"]), cancellation);
            await git.Run(space, Work(space, copy, ["read-tree", "--reset", "-u", start]), cancellation);
            await git.Run(space, Work(space, copy, ["clean", "-fdq"]), cancellation);
            await lfs.Materialize(space, copy.ProductId, copy.Folder, cancellation);
            await git.Try(space, Work(space, copy, ["update-index", "-q", "--refresh"]), cancellation);
            return true;
        }
        catch (WorkerException)
        {
            await space.Machine.Shell("chmod -R u+w \"$1\" 2>/dev/null; rm -rf \"$1\" \"$2\" \"$2.commit\"", [copy.Folder, prepared], cancellation);
            return false;
        }
    }

    private GitCall Work(SuiteSpace space, ChangeCopy copy, IReadOnlyList<string> arguments)
        => new() { Directory = space.Metadata(copy.ChangeId), WorkTree = copy.Folder, Arguments = arguments, LfsStorage = $"{space.Repository(copy.ProductId)}/lfs" };

    private GitCall Signed(SuiteSpace space, ChangeCopy copy, IReadOnlyList<string> arguments, string title, IReadOnlyList<Contributor> credits)
    {
        List<(string Name, string Email)> people = [.. credits.Select(person => (Name: Clean(person.Name), Email: Clean(person.Email))).Where(person => person.Name.Length > 0).Distinct()];
        string message = title.Trim().Length > 0 ? title.Trim() : "Change";

        if (people.Count > 1)
        {
            message += "\n\n" + string.Join("\n", people.Skip(1).Select(person => $"Co-authored-by: {person.Name} <{person.Email}>"));
        }

        Dictionary<string, string> environment = [];

        if (people.Count > 0)
        {
            environment["GIT_AUTHOR_NAME"] = people[0].Name;
            environment["GIT_AUTHOR_EMAIL"] = people[0].Email;
        }

        return Work(space, copy, arguments) with { Input = message + "\n", Environment = environment };
    }

    private string Clean(string text)
        => string.Concat(text.Where(item => item is not ('<' or '>') && !char.IsControl(item))).Trim();

    private Task Describe(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation)
        => space.Machine.Shell("printf '%s\\n%s\\n%s\\n' \"$2\" \"$3\" \"$4\" > \"$1/dev-change\"", [space.Metadata(copy.ChangeId), copy.ProductId, copy.Name, copy.LineId], cancellation);

    private async Task Stage(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation)
    {
        // Metadata the AI made would turn a folder into a nested repository, or take files out of the commit.
        await space.Machine.Shell("mkdir -p \"$1\" && find \"$1\" -mindepth 1 -name .git -prune -exec rm -rf {} +", [copy.Folder], cancellation);
        await git.Run(space, Work(space, copy, ["add", "-A", "--", "."]), cancellation);
    }

    private Task Publish(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation)
        => git.Run(space, new GitCall { Directory = space.Repository(copy.ProductId), Arguments = ["fetch", "--quiet", "--no-tags", "--no-write-fetch-head", space.Metadata(copy.ChangeId), $"+refs/heads/change:refs/heads/changes/{copy.ChangeId}"] }, cancellation);

    private async Task<CheckpointResult> Commit(SuiteSpace space, ChangeCopy copy, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation)
    {
        await Stage(space, copy, cancellation);
        string tree = (await git.Run(space, Work(space, copy, ["write-tree"]), cancellation)).Trim();
        string head = (await git.Run(space, Work(space, copy, ["rev-parse", "refs/heads/change"]), cancellation)).Trim();

        if (tree != (await git.Run(space, Work(space, copy, ["rev-parse", $"{head}^{{tree}}"]), cancellation)).Trim())
        {
            head = (await git.Run(space, Signed(space, copy, ["commit-tree", tree, "-p", head, "-F", "-"], title, credits), cancellation)).Trim();
            await git.Run(space, Work(space, copy, ["update-ref", "refs/heads/change", head]), cancellation);
        }

        await Publish(space, copy, cancellation);
        await lfs.Materialize(space, copy.ProductId, copy.Folder, cancellation);
        await git.Try(space, Work(space, copy, ["update-index", "-q", "--refresh"]), cancellation);
        string line = await repositories.Head(space, copy.ProductId, copy.LineId, cancellation);
        CommandResult common = await git.Try(space, Work(space, copy, ["merge-base", head, line]), cancellation);
        bool altered = common.IsSuccess && !(await git.Try(space, Work(space, copy, ["diff", "--quiet", common.Output.Trim(), head]), cancellation)).IsSuccess;
        return new CheckpointResult { Commit = head, HasChanges = altered };
    }

    private async Task Undo(SuiteSpace space, ChangeCopy copy, string head, CancellationToken cancellation)
    {
        await git.Try(space, Work(space, copy, ["merge", "--quit"]), cancellation);
        await git.Run(space, Work(space, copy, ["update-ref", "refs/heads/change", head]), cancellation);
        await git.Run(space, Work(space, copy, ["read-tree", "--reset", "-u", head]), cancellation);
        await git.Run(space, Work(space, copy, ["clean", "-fdq"]), cancellation);
        await Publish(space, copy, cancellation);
        await lfs.Materialize(space, copy.ProductId, copy.Folder, cancellation);
        await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", $"{space.Metadata(copy.ChangeId)}/dev-merging"] }, cancellation);
    }

    // Commits what the merge came to on the change's branch, in the repository too.
    private async Task<string> Join(SuiteSpace space, ChangeCopy copy, MergeState merge, IReadOnlyList<string> parents, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation)
    {
        foreach (string path in merge.Chosen)
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", $"{copy.Folder}/{path}.from-line"] }, cancellation);
        }

        await Stage(space, copy, cancellation);
        string tree = (await git.Run(space, Work(space, copy, ["write-tree"]), cancellation)).Trim();
        string commit = (await git.Run(space, Signed(space, copy, ["commit-tree", tree, .. parents.SelectMany(parent => (string[])["-p", parent]), "-F", "-"], title, credits), cancellation)).Trim();
        await git.Run(space, Work(space, copy, ["update-ref", "refs/heads/change", commit]), cancellation);
        await Publish(space, copy, cancellation);
        return commit;
    }

    // Ends a merge that was committed, after which there is nothing to undo.
    private async Task<CheckpointResult> Joined(SuiteSpace space, ChangeCopy copy, MergeState merge, string commit, CancellationToken cancellation)
    {
        await git.Run(space, Work(space, copy, ["merge", "--quit"]), cancellation);
        await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", $"{space.Metadata(copy.ChangeId)}/dev-merging"] }, cancellation);
        await lfs.Materialize(space, copy.ProductId, copy.Folder, cancellation);
        bool altered = !(await git.Try(space, Work(space, copy, ["diff", "--quiet", merge.Line, commit]), cancellation)).IsSuccess;
        return new CheckpointResult { Commit = commit, HasChanges = altered };
    }

    // What cannot be merged and is only chosen between: a file Git LFS keeps, or one git takes for binary.
    private async Task<bool> IsChosen(SuiteSpace space, string metadata, string blob, CancellationToken cancellation)
        => await Pointed(space, metadata, blob, cancellation) is not null
            || (await space.Machine.Shell("[ \"$(git --git-dir=\"$1\" cat-file blob \"$2\" | head -c 8000 | tr -d '\\0' | wc -c)\" = \"$(git --git-dir=\"$1\" cat-file blob \"$2\" | head -c 8000 | wc -c)\" ] || echo binary", [metadata, blob], cancellation)).Length > 0;

    private async Task<LfsObject?> Pointed(SuiteSpace space, string metadata, string blob, CancellationToken cancellation)
    {
        long size = long.Parse((await git.Run(space, new GitCall { Directory = metadata, Arguments = ["cat-file", "-s", blob] }, cancellation)).Trim(), CultureInfo.InvariantCulture);
        return size < 1024 ? lfs.Pointer(await git.Run(space, new GitCall { Directory = metadata, Arguments = ["cat-file", "blob", blob] }, cancellation)) : null;
    }

    // Writes the whole content of one version of a file, from Git LFS when the version is a pointer.
    private async Task Extract(SuiteSpace space, string productId, string metadata, string blob, string target, CancellationToken cancellation)
    {
        string stored = await Pointed(space, metadata, blob, cancellation) is { } pointed ? lfs.Location(space, productId, pointed.Id) : "";
        await space.Machine.Shell("rm -f \"$3\"; if [ -n \"$4\" ] && [ -f \"$4\" ]; then cp --reflink=auto \"$4\" \"$3\" && chmod 644 \"$3\"; else git --git-dir=\"$1\" cat-file blob \"$2\" > \"$3\"; fi", [metadata, blob, target, stored], cancellation);
    }
}
