namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The copies changes are worked on in, and the copies of states that are only read. Each is made from one that is there
/// already, in which git writes only the files that differ: a change's from its line's base, which is what the last
/// merged change left, what it built included, and a read one from the last one of its line. Their git indexes are kept
/// outside them and come along, so git need not read a file again to know that it is unaltered.
/// </summary>
internal interface ICopyStore
{
    /// <summary>Gets the copy of a state that is only read, made when it is not there. Nothing may write to it.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The line it is of, whose next one is made from it.</param>
    /// <param name="commit">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Its folder, kept until what is returned is disposed.</returns>
    Task<IHeldFolder> Read(SuiteSpace space, string productId, string lineId, string commit, CancellationToken cancellation = default);

    /// <summary>Gets a copy of a state of a change that is only read, such as to answer a question, and lets the one of the last time go.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="productId">The product.</param>
    /// <param name="lineId">The change's line, whose last copy the first one is made from.</param>
    /// <param name="commit">The state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Its folder, kept until what is returned is disposed.</returns>
    Task<IHeldFolder> ReadChange(SuiteSpace space, string changeId, string productId, string lineId, string commit, CancellationToken cancellation = default);

    /// <summary>Gets a change's copy with the files of a state in it, made when it is not there. What was built in it stays.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="product">The product, with the change's line and the state; without one, a copy that is there stays as it is, and a new one holds the change's own or else its line's.</param>
    /// <param name="keepsUnsent">Whether files that differ stay where the state is the one they were made on or the last one sent from here, as nothing newer is known elsewhere.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The copy.</returns>
    Task<ChangeCopy> Ensure(SuiteSpace space, string changeId, ProductSource product, bool keepsUnsent = false, CancellationToken cancellation = default);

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
    /// Keeps a copy's files as they are in a commit of their own, built on the state the copy was given, without altering
    /// the copy, so that work in it goes on.
    /// </summary>
    /// <param name="space">The suite.</param>
    /// <param name="copy">The copy.</param>
    /// <param name="isUnderWay">Whether work goes on, so that a very large file still being written is left out.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The commit and the state it is built on, which are the same when nothing differs.</returns>
    Task<(string Commit, string Base)> Look(SuiteSpace space, ChangeCopy copy, bool isUnderWay, CancellationToken cancellation = default);

    /// <summary>Deletes a change's copy, and its branch unless it was merged, since what a merged change altered is still shown.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is gone.</returns>
    Task Delete(SuiteSpace space, string changeId, CancellationToken cancellation = default);

    /// <summary>Makes the files of a merged change's copy, ignored ones included, the base the next change of its line starts from.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="lineId">The line, or null for the copy's own when the change was merged.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task.</returns>
    Task Retire(SuiteSpace space, string changeId, string? lineId, CancellationToken cancellation = default);

    /// <summary>Removes a change's copy, keeping its branch, unless work is under way or the copy holds edits no commit does.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="changeId">The change.</param>
    /// <param name="isBusy">Whether work on the change is under way.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>Whether no copy of the change is left.</returns>
    Task<bool> Free(SuiteSpace space, string changeId, Func<bool> isBusy, CancellationToken cancellation = default);

    /// <summary>Removes read copies that nothing reads.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="idleDays">The days one was not asked for before it goes.</param>
    /// <param name="withLast">Whether the last one of each line goes too, and the bases, from which the next are made.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task.</returns>
    Task Sweep(SuiteSpace space, int idleDays, bool withLast, CancellationToken cancellation = default);

    /// <summary>Deletes a product's repository, the copies of its changes and those that are read.</summary>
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
/// <param name="folders">Copies and removes folders.</param>
internal sealed class CopyStore(IGit git, ILfs lfs, IRepositoryStore repositories, IFolders folders) : ICopyStore
{
    private readonly long largeFile = 100L * 1024 * 1024;

    private readonly ConcurrentDictionary<string, int> reading = new();

    private readonly string nearest = """
        shared=$1; shift
        for line; do
          name=$(cat "$line/last" 2>/dev/null)
          [ -n "$name" ] && [ -d "$shared/$name" ] && [ -f "$shared/$name.index" ] && printf %s "$shared/$name" && exit 0
        done
        name=$(ls -1t "$shared" 2>/dev/null | sed -n 's/\.index$//p' | head -n1)
        [ -n "$name" ] && [ -d "$shared/$name" ] && printf %s "$shared/$name" && exit 0
        for line; do
          [ -d "$line/base" ] && [ -f "$line/base.index" ] && printf %s "$line/base" && exit 0
        done
        true
        """;

    /// <inheritdoc />
    public Task<IHeldFolder> Read(SuiteSpace space, string productId, string lineId, string commit, CancellationToken cancellation = default)
        => Read(space, productId, commit, [Line(space, productId, lineId)], cancellation);

    /// <inheritdoc />
    public async Task<IHeldFolder> ReadChange(SuiteSpace space, string changeId, string productId, string lineId, string commit, CancellationToken cancellation = default)
    {
        string asked = Line(space, productId, Asked(changeId));
        string before = (await space.Machine.Shell("cat \"$1/last\" 2>/dev/null; true", [asked], cancellation)).Trim();
        IHeldFolder held = await Read(space, productId, commit, [asked, Line(space, productId, lineId)], cancellation);

        // Every question may find newer files, so what the last one was asked of goes once nothing else has to do with it.
        if (before.Length > 0 && before != commit)
        {
            using IDisposable locked = await space.Lock(cancellation);
            string old = $"{space.Root}/shared/{productId.AsId()}/{before.AsId()}";
            if (!reading.ContainsKey(old) && (await space.Machine.Shell("for file in \"$1\"/*/last; do [ -f \"$file\" ] && [ \"$(cat \"$file\")\" = \"$2\" ] && echo used; done; true", [$"{space.Root}/lines/{productId.AsId()}", before], cancellation)).Length == 0)
            {
                await folders.Remove(space, [old, $"{old}.index"], cancellation);
            }
        }

        return held;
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
    public async Task<ChangeCopy> Ensure(SuiteSpace space, string changeId, ProductSource product, bool keepsUnsent = false, CancellationToken cancellation = default)
    {
        string productId = product.ProductId;
        string branch = Branch(changeId);
        ChangeCopy wanted = new() { ChangeId = changeId, ProductId = productId, Name = product.Name.AsName(), LineId = product.LineId, Root = space.Copy(changeId) };
        ChangeCopy? existing = await Find(space, changeId, cancellation);
        string start = product.Commit ?? await repositories.Find(space, productId, branch, cancellation) ?? await repositories.Head(space, productId, product.LineId, cancellation);
        await lfs.Prepare(space, cancellation);

        if (existing is not null && existing.ProductId == productId)
        {
            using IDisposable locked = await space.Lock(cancellation);

            if (existing.Name != wanted.Name)
            {
                await space.Machine.Shell("mv -T \"$1\" \"$2\"", [existing.Folder, wanted.Folder], cancellation);
            }

            if (product.Commit is not null && !(keepsUnsent && await IsKnown(space, wanted, start, cancellation)))
            {
                // Files left half switched are nobody's work; describing the copy takes the mark away.
                await space.Machine.Shell("touch \"$1\"", [Switching(space, changeId)], cancellation);
                await Switch(space, productId, wanted.Folder, Index(space, changeId), start, cancellation);
                await git.Try(space, new GitCall { Directory = space.Repository(productId), Arguments = ["update-ref", "-d", Sent(changeId)] }, cancellation);
            }
        }
        else
        {
            await Make(space, wanted, start, cancellation);
        }

        if (existing is null || product.Commit is not null)
        {
            await Point(space, productId, branch, start, cancellation);
            await Point(space, productId, Started(changeId), start, cancellation);
        }

        await Describe(space, wanted, cancellation);
        return wanted;
    }

    /// <inheritdoc />
    public async Task<CheckpointResult> Checkpoint(SuiteSpace space, ChangeCopy copy, string title, IReadOnlyList<Contributor> credits, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string tree = await Stage(space, copy, false, cancellation);
        string head = await repositories.Find(space, copy.ProductId, Branch(copy.ChangeId), cancellation) ?? throw new WorkerException("The change has no commit.");

        if (tree != await Tree(space, copy, head, cancellation))
        {
            head = (await git.Run(space, Work(space, copy, ["commit-tree", tree, "-p", head, "-F", "-"]).Signed(title, credits), cancellation)).Trim();
            await Point(space, copy.ProductId, Branch(copy.ChangeId), head, cancellation);
        }

        // A runner's repository need not have the line, where nobody asks what the change altered of it either.
        string? line = await repositories.Find(space, copy.ProductId, $"refs/heads/lines/{copy.LineId.AsId()}", cancellation);
        CommandResult? common = line is null ? null : await git.Try(space, Work(space, copy, ["merge-base", head, line]), cancellation);
        string start = common is { IsSuccess: true } ? common.Output.Trim() : await repositories.Find(space, copy.ProductId, Started(copy.ChangeId), cancellation) ?? head;
        return new CheckpointResult { Commit = head, HasChanges = tree != await Tree(space, copy, start, cancellation) };
    }

    /// <inheritdoc />
    public async Task<(string Commit, string Base)> Look(SuiteSpace space, ChangeCopy copy, bool isUnderWay, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        return await Keep(space, copy, isUnderWay, cancellation);
    }

    /// <inheritdoc />
    public async Task Delete(SuiteSpace space, string changeId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        await folders.Remove(space, [space.Update(changeId), space.Copy(changeId), space.Metadata(changeId), space.Outgoing(changeId)], cancellation);
        await space.Machine.Shell("rm -rf \"$1\"/lines/*/\"$2\"; true", [space.Root, Asked(changeId).AsId()], cancellation);
        await space.Machine.Shell("for repository in \"$1\"/repos/*.git; do [ -d \"$repository\" ] || continue; git --git-dir=\"$repository\" for-each-ref --format='delete %(refname)' \"refs/looking/$2\" \"refs/sent/$2\" \"refs/starts/$2\" \"refs/pushed/$2\" \"refs/updating/$2\" | git --git-dir=\"$repository\" update-ref --stdin; git --git-dir=\"$repository\" rev-parse --verify --quiet \"refs/merged/$2\" >/dev/null || git --git-dir=\"$repository\" update-ref -d \"refs/heads/changes/$2\" 2>/dev/null; done; true", [space.Root, changeId.AsId()], cancellation);
    }

    /// <inheritdoc />
    public async Task Retire(SuiteSpace space, string changeId, string? lineId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);

        if (await Find(space, changeId, cancellation) is not { } copy
            || (lineId is null && await repositories.Find(space, copy.ProductId, $"refs/merged/{changeId.AsId()}", cancellation) is null))
        {
            return;
        }

        string line = Line(space, copy.ProductId, lineId ?? copy.LineId);
        await folders.Remove(space, [$"{line}/base", $"{line}/base.index"], cancellation);
        await space.Machine.Shell("[ -d \"$1\" ] && [ -f \"$2\" ] || exit 0; mkdir -p \"$3\" && mv -T \"$1\" \"$3/base\" && mv -T \"$2\" \"$3/base.index\"", [copy.Folder, Index(space, changeId), line], cancellation);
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

        // What never reached Dev is only here.
        if ((await space.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "ls \"$1\"/*.pack >/dev/null 2>&1", "sh", space.Outgoing(changeId)] }, cancellation)).IsSuccess)
        {
            return false;
        }

        // Kept as a commit, so that what the copy's index names is not taken for unused while the copy stays.
        string tree = await Tree(space, copy, (await Keep(space, copy, false, cancellation)).Commit, cancellation);

        foreach (string reference in (string[])[Branch(changeId), Sent(changeId), Started(changeId)])
        {
            if (await repositories.Find(space, copy.ProductId, reference, cancellation) is { } commit && tree == await Tree(space, copy, commit, cancellation))
            {
                await folders.Remove(space, [space.Copy(changeId), space.Metadata(changeId)], cancellation);
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public async Task Sweep(SuiteSpace space, int idleDays, bool withLast, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string found = await space.Machine.Shell("cd \"$1\" || exit 0; find shared -mindepth 2 -maxdepth 2 -name '*.index' ${2:+-mtime \"+$2\"} 2>/dev/null; find shared -mindepth 2 -maxdepth 2 -name '.*' -mmin +1440 2>/dev/null; true", [space.Root, idleDays > 0 ? $"{idleDays - 1}" : ""], cancellation);
        HashSet<string> last = withLast ? [] : [.. (await space.Machine.Shell("cd \"$1\" && for file in lines/*/*/last; do case $file in */asked-*) continue ;; esac; [ -f \"$file\" ] && product=${file#lines/} && printf 'shared/%s/%s\\n' \"${product%%/*}\" \"$(cat \"$file\")\"; done; true", [space.Root], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries)];
        List<string> gone = [];

        foreach (string entry in found.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string name = entry.EndsWith(".index", StringComparison.Ordinal) ? entry[..^".index".Length] : entry;

            if (!last.Contains(name) && !reading.ContainsKey($"{space.Root}/{name}"))
            {
                gone.AddRange([$"{space.Root}/{name}", $"{space.Root}/{name}.index"]);
            }
        }

        if (withLast)
        {
            gone.AddRange((await space.Machine.Shell("for folder in \"$1\"/lines/*/*/base; do [ -d \"$folder\" ] && printf '%s\\n%s\\n' \"$folder\" \"$folder.index\"; done; true", [space.Root], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries));
        }

        foreach (string[] some in gone.Chunk(200))
        {
            await folders.Remove(space, some, cancellation);
        }

        // A state is kept for what was made of it.
        await space.Machine.Shell("for repository in \"$1\"/repos/*.git; do [ -d \"$repository\" ] && [ -z \"$(find \"$repository/fetched\" -mmin -60 2>/dev/null)\" ] || continue; product=${repository##*/}; git --git-dir=\"$repository\" for-each-ref --format='%(refname)' refs/states/ | while read -r name; do [ -d \"$1/shared/${product%.git}/${name#refs/states/}\" ] || printf 'delete %s\\n' \"$name\"; done | git --git-dir=\"$repository\" update-ref --stdin; done; true", [space.Root], cancellation);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> DeleteProduct(SuiteSpace space, string productId, CancellationToken cancellation = default)
    {
        using IDisposable held = await space.Lock(cancellation);
        string output = await space.Machine.Shell("for file in \"$1\"/gits/*/dev-change; do [ -f \"$file\" ] && [ \"$(head -n1 \"$file\")\" = \"$2\" ] && basename \"$(dirname \"$file\")\"; done; true", [space.Root, productId.AsId()], cancellation);
        string[] changes = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        string shared = $"{space.Root}/shared/{productId}";
        string lines = $"{space.Root}/lines/{productId}";
        string[] kept = (await space.Machine.Shell("for folder in \"$1\"/* \"$1\"/.[!.]* \"$2\"/*/*; do [ -e \"$folder\" ] && printf '%s\\n' \"$folder\"; done; true", [shared, lines], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        await folders.Remove(space, [.. changes.SelectMany(change => (string[])[space.Copy(change), space.Metadata(change), space.Outgoing(change)]), .. kept, shared, lines, space.Repository(productId), $"{space.Root}/imports/{productId}"], cancellation);
        return changes;
    }

    private string Line(SuiteSpace space, string productId, string lineId)
        => $"{space.Root}/lines/{productId.AsId()}/{lineId.AsId()}";

    private string Index(SuiteSpace space, string changeId)
        => $"{space.Metadata(changeId)}/index";

    private string Switching(SuiteSpace space, string changeId)
        => $"{space.Metadata(changeId)}/dev-switching";

    private string Branch(string changeId)
        => $"refs/heads/changes/{changeId.AsId()}";

    private string Sent(string changeId)
        => $"refs/sent/{changeId.AsId()}";

    private string Started(string changeId)
        => $"refs/starts/{changeId.AsId()}";

    // The line a change's questions have of their own, so that each one's files are made from those of the last.
    private string Asked(string changeId)
        => $"asked-{changeId}";

    // Made from the last one of the first line that has one, which differs least; failing that, from any of the product's
    // or else what the last merged change left.
    private async Task<IHeldFolder> Read(SuiteSpace space, string productId, string commit, IReadOnlyList<string> lines, CancellationToken cancellation)
    {
        string shared = $"{space.Root}/shared/{productId.AsId()}";
        string target = $"{shared}/{commit.AsId()}";
        HeldFolder held = Hold(space, target);

        try
        {
            using IDisposable locked = await space.Lock(cancellation);

            if (!(await space.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "[ -d \"$1\" ] && touch \"$1.index\"", "sh", target] }, cancellation)).IsSuccess)
            {
                string temporary = $"{shared}/.{Guid.NewGuid():N}";
                string from = (await space.Machine.Shell(nearest, [shared, .. lines], cancellation)).Trim();

                try
                {
                    await Start(space, from.Length == 0 ? null : from, temporary, $"{temporary}.index", cancellation);
                    await Switch(space, productId, temporary, $"{temporary}.index", commit, cancellation);
                    await space.Machine.Shell("mv -T \"$1\" \"$2\" && mv -T \"$1.index\" \"$2.index\" && touch \"$2.index\"", [temporary, target], cancellation);
                }
                catch
                {
                    await folders.Remove(space, [temporary, $"{temporary}.index"], CancellationToken.None);
                    throw;
                }
            }

            await space.Machine.Shell("mkdir -p \"$1\" && printf %s \"$2\" > \"$1/last\"", [lines[0], commit], cancellation);
            return held;
        }
        catch
        {
            held.Dispose();
            throw;
        }
    }

    // Whether a state is the last one that was sent of a copy, or the one its work began from where nothing was, so that
    // what else is in the copy is newer. One from before what was sent was gone back to on purpose, as a backup does.
    private async Task<bool> IsKnown(SuiteSpace space, ChangeCopy copy, string state, CancellationToken cancellation)
    {
        if (await repositories.Find(space, copy.ProductId, Started(copy.ChangeId), cancellation) is not { } began
            || (await space.Machine.Run(new MachineCommand { Arguments = ["test", "-e", Switching(space, copy.ChangeId)] }, cancellation)).IsSuccess)
        {
            return false;
        }

        bool isSent = await repositories.Find(space, copy.ProductId, $"{Sent(copy.ChangeId)}^1", cancellation) == began;
        return await Tree(space, copy, state, cancellation) == await Tree(space, copy, isSent ? Sent(copy.ChangeId) : began, cancellation);
    }

    private HeldFolder Hold(SuiteSpace space, string folder)
    {
        reading.AddOrUpdate(folder, 1, (_, count) => count + 1);
        return new(folder, () =>
        {
            if (reading.AddOrUpdate(folder, 0, (_, count) => count - 1) <= 0)
            {
                reading.TryRemove(new KeyValuePair<string, int>(folder, 0));
            }
        });
    }

    private async Task Make(SuiteSpace space, ChangeCopy copy, string start, CancellationToken cancellation)
    {
        string line = Line(space, copy.ProductId, copy.LineId);
        string index = Index(space, copy.ChangeId);
        bool hasBase;

        using (await space.Lock(cancellation))
        {
            await folders.Remove(space, [copy.Root, space.Metadata(copy.ChangeId)], cancellation);
            await space.Machine.Shell("mkdir -p \"$1\" \"$2\"", [copy.Root, space.Metadata(copy.ChangeId)], cancellation);
            hasBase = (await space.Machine.Run(new MachineCommand { Arguments = ["test", "-f", $"{line}/base.index"] }, cancellation)).IsSuccess;

            if (hasBase)
            {
                try
                {
                    await Start(space, $"{line}/base", copy.Folder, index, cancellation);
                    await Switch(space, copy.ProductId, copy.Folder, index, start, cancellation);
                    return;
                }
                catch (WorkerException)
                {
                    await folders.Remove(space, [$"{line}/base", $"{line}/base.index", copy.Folder, index], cancellation);
                }
            }
        }

        using IHeldFolder read = await Read(space, copy.ProductId, copy.LineId, start, cancellation);
        using IDisposable locked = await space.Lock(cancellation);
        await Start(space, read.Folder, copy.Folder, index, cancellation);
    }

    // A folder like another and the index that says what is in it; without another, both hold nothing.
    private async Task Start(SuiteSpace space, string? from, string folder, string index, CancellationToken cancellation)
    {
        if (from is null)
        {
            await folders.Create(space, folder, cancellation);
            return;
        }

        await folders.Clone(space, from, folder, cancellation);
        await space.Machine.Shell("cp -p \"$1.index\" \"$2\"", [from, index], cancellation);
    }

    // Git writes only the files that differ, and what it ignores stays.
    private async Task Switch(SuiteSpace space, string productId, string folder, string index, string commit, CancellationToken cancellation)
    {
        string noted = $"{index}.noted";
        GitCall Call(IReadOnlyList<string> arguments)
            => new()
            {
                Directory = space.Repository(productId),
                WorkTree = folder,
                Arguments = arguments,
                Environment = new Dictionary<string, string>(lfs.Variables(space, productId, noted)) { ["GIT_INDEX_FILE"] = index }
            };

        // A lock left by what was stopped in the middle would keep git out for ever; this is done by one at a time.
        await space.Machine.Shell("rm -f \"$1\" \"$2.lock\"; [ ! -L \"$3\" ] || rm -f \"$3\"; mkdir -p \"$3\"", [noted, index, folder], cancellation);
        await git.Try(space, Call(["update-index", "-q", "--refresh"]), cancellation);
        await git.Run(space, Call(["read-tree", "--reset", "-u", commit]), cancellation);
        await git.Run(space, Call(["clean", "-ffdq"]), cancellation);
        await lfs.Materialize(space, productId, folder, noted, cancellation);
        await git.Try(space, Call(["update-index", "-q", "--refresh"]), cancellation);
    }

    private async Task<(string Commit, string Base)> Keep(SuiteSpace space, ChangeCopy copy, bool isUnderWay, CancellationToken cancellation)
    {
        string start = await repositories.Find(space, copy.ProductId, Started(copy.ChangeId), cancellation) ?? throw new WorkerException("The change has no commit.");
        string tree = await Stage(space, copy, isUnderWay, cancellation);

        if (tree == await Tree(space, copy, start, cancellation))
        {
            return (start, start);
        }

        string looked = $"refs/looking/{copy.ChangeId.AsId()}";

        // The same files make the same commit, which may have been sent already.
        if (await repositories.Find(space, copy.ProductId, looked, cancellation) is { } last && tree == await Tree(space, copy, last, cancellation)
            && (await git.Try(space, Work(space, copy, ["rev-parse", "--verify", "--quiet", $"{last}^"]), cancellation)).Output.Trim() == start)
        {
            return (last, start);
        }

        string commit = (await git.Run(space, Work(space, copy, ["commit-tree", tree, "-p", start, "-F", "-"]).Signed("Work under way", []), cancellation)).Trim();
        await Point(space, copy.ProductId, looked, commit, cancellation);
        return (commit, start);
    }

    private GitCall Work(SuiteSpace space, ChangeCopy copy, IReadOnlyList<string> arguments)
        => new()
        {
            Directory = space.Repository(copy.ProductId),
            WorkTree = copy.Folder,
            Arguments = arguments,
            Environment = new Dictionary<string, string>(lfs.Variables(space, copy.ProductId)) { ["GIT_INDEX_FILE"] = Index(space, copy.ChangeId) }
        };

    private Task Point(SuiteSpace space, string productId, string reference, string commit, CancellationToken cancellation)
        => git.Run(space, new GitCall { Directory = space.Repository(productId), Arguments = ["update-ref", reference, commit] }, cancellation);

    // When a copy was last used is told by a file of its own, since tidying writes into the folder around it.
    private Task Describe(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation)
        => space.Machine.Shell("printf '%s\\n%s\\n%s\\n' \"$2\" \"$3\" \"$4\" > \"$1/dev-change\" && touch \"$1/dev-used\" && rm -f \"$1/dev-switching\"", [space.Metadata(copy.ChangeId), copy.ProductId, copy.Name, copy.LineId], cancellation);

    private async Task<string> Tree(SuiteSpace space, ChangeCopy copy, string commit, CancellationToken cancellation)
        => (await git.Run(space, Work(space, copy, ["rev-parse", $"{commit}^{{tree}}"]), cancellation)).Trim();

    // Takes the files as they are into the copy's index, and gives their tree.
    private async Task<string> Stage(SuiteSpace space, ChangeCopy copy, bool isUnderWay, CancellationToken cancellation)
    {
        await space.Machine.Shell("[ ! -L \"$1\" ] || rm -f \"$1\"; mkdir -p \"$1\"; rm -f \"$2.lock\"", [copy.Folder, Index(space, copy.ChangeId)], cancellation);
        string[] held = isUnderWay ? await Held(space, copy, cancellation) : [];
        string[] adding = ["add", "-A", "--", ".", .. held.Select(path => $":(exclude,literal){path}")];
        CommandResult added = await git.Try(space, Work(space, copy, adding), cancellation);
        string before = await repositories.Find(space, copy.ProductId, Started(copy.ChangeId), cancellation) ?? throw new WorkerException("The change has no commit.");

        // Metadata the AI made would turn a folder into a repository of its own, whose files are then not the product's.
        if (!added.IsSuccess || TreeChangeExtensions.Parse(await git.Run(space, Work(space, copy, ["diff-index", "--cached", "--raw", "--no-renames", "--no-abbrev", "-z", before]), cancellation)).Any(change => change.IsRepository))
        {
            await space.Machine.Shell("find \"$1\" -mindepth 1 -name .git -prune -exec rm -rf {} +", [copy.Folder], cancellation);
            await git.Run(space, Work(space, copy, ["rm", "-r", "-f", "-q", "--cached", "--ignore-unmatch", "--", .. await Repositories(space, copy, before, cancellation)]), cancellation);
            await git.Run(space, Work(space, copy, adding), cancellation);
        }

        return (await git.Run(space, Work(space, copy, ["write-tree"]), cancellation)).Trim();
    }

    private async Task<string[]> Repositories(SuiteSpace space, ChangeCopy copy, string before, CancellationToken cancellation)
        => [.. TreeChangeExtensions.Parse(await git.Run(space, Work(space, copy, ["diff-index", "--cached", "--raw", "--no-renames", "--no-abbrev", "-z", before]), cancellation)).Where(change => change.IsRepository).Select(change => $":(literal){change.Path}").DefaultIfEmpty(":(literal).git")];

    // Very large files that are not the same as at the last look, which may still be written to.
    private async Task<string[]> Held(SuiteSpace space, ChangeCopy copy, CancellationToken cancellation)
    {
        string script = """
            cd "$1" || exit 0
            : > "$2.new"
            xargs -0 -r sh -c 'for file; do
              [ -f "$file" ] && [ ! -L "$file" ] || continue
              [ "$(stat -c %s -- "$file")" -gt "$0" ] && printf "%s %s\0" "$(stat -c "%s-%.9Y" -- "$file")" "$file"
            done; true' "$3" > "$2.new"
            [ -f "$2" ] || : > "$2"
            tr '\0' '\n' < "$2" > "$2.known"
            grep -zvxFf "$2.known" "$2.new"
            mv "$2.new" "$2"
            true
            """;
        // Git tells these by their dates alone, without reading them.
        string altered = await git.Run(space, Work(space, copy, ["diff-files", "--name-only", "-z"]), cancellation)
            + await git.Run(space, Work(space, copy, ["ls-files", "-z", "-o", "--exclude-standard", "--", "."]), cancellation);

        if (altered.Length == 0)
        {
            return [];
        }

        await using MemoryStream list = new(Encoding.UTF8.GetBytes(altered));
        CommandResult found = await space.Machine.Must(new MachineCommand { Arguments = ["sh", "-c", script, "sh", copy.Folder, $"{space.Metadata(copy.ChangeId)}/large", $"{largeFile}"], Input = list, IsWhole = true }, cancellation);
        return [.. found.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(entry => entry[(entry.IndexOf(' ', StringComparison.Ordinal) + 1)..])];
    }
}
