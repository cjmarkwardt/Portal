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

    /// <summary>
    /// Keeps a copy's files as they are in a commit of their own, without touching the copy, so work in it goes on.
    /// </summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit, which the product's repository has.</returns>
    Task<string> Look(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation = default);

    /// <summary>Makes the product's folder of a copy hold exactly the files of a folder of this computer.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="folder">The folder of this computer.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it does.</returns>
    Task Replace(SuiteSpace space, ChangeCopy copy, string folder, CancellationToken cancellation = default);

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
/// <param name="trees">Writes states out.</param>
internal sealed class CopyStore(IGit git, ILfs lfs, IRepositoryStore repositories, IMachine host, ITreeWriter trees) : ICopyStore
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

        string temporary = $"{folder}/.{Guid.NewGuid():N}";

        try
        {
            await trees.Checkout(space, productId, commit, temporary, cancellation);
            await space.Machine.Shell("mv -T \"$1\" \"$2\" 2>/dev/null || [ -d \"$2\" ]; find \"$3\" -mindepth 1 -maxdepth 1 -mtime +3 ! -path \"$2\" -exec rm -rf {} +", [temporary, target, folder], cancellation);
        }
        finally
        {
            await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-rf", temporary] }, CancellationToken.None);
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
            await Used(space, changeId, cancellation);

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
        await Used(space, changeId, cancellation);
        return wanted;
    }

    /// <inheritdoc />
    public async Task<CheckpointResult> Checkpoint(SuiteSpace space, ChangeCopy copy, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        return await Commit(space, copy, title, credits, cancellation);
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
    public async Task Restart(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string line = await repositories.Head(space, copy.ProductId, copy.LineId, cancellation);
        await git.Run(space, Work(space, copy, ["update-ref", "refs/heads/change", line]), cancellation);
        await git.Run(space, Work(space, copy, ["read-tree", line]), cancellation);
    }

    /// <inheritdoc />
    public async Task Delete(SuiteSpace space, string changeId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        await space.Machine.Run(new MachineCommand { Arguments = ["rm", "-f", space.Update(changeId)] }, cancellation);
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
        => Work(space, copy, arguments).Signed(title, credits);

    // When a copy was last used is told by a file of its own, since tidying writes into the folder around it.
    private Task Used(SuiteSpace space, string changeId, CancellationToken cancellation)
        => space.Machine.Shell("touch \"$1/dev-used\"", [space.Metadata(changeId)], cancellation);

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

}
