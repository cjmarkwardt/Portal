namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Removes what a suite keeps that nothing needs any longer.
/// </summary>
internal interface ITidier
{
    /// <summary>
    /// Packs what is new, removes old leftovers, git data and large files nothing reaches, Setup images no script asks for any longer, the
    /// copies of changes idle for two weeks and, near the disk limit, idle copies and caches; then gives the freed space back.
    /// </summary>
    /// <param name="space">The suite.</param>
    /// <param name="keep">The commits of each product to keep though no line may reach them.</param>
    /// <param name="isWorking">Whether anything of the suite is being worked on.</param>
    /// <param name="isBusy">Whether a change is being worked on.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task.</returns>
    Task Tidy(SuiteSpace space, IReadOnlyDictionary<string, IReadOnlyList<string>> keep, Func<bool> isWorking, Func<string, bool> isBusy, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Tidier(ISandbox sandbox, IGit git, IRepositoryStore repositories, ICopyStore copies, IActionsReader actions, ILfsStates states, IRemovalGate removals) : ITidier
{
    private readonly double fullShare = 0.9;

    private readonly int idleDays = 14;

    private readonly int readDays = 3;

    private readonly TimeSpan unnamed = TimeSpan.FromDays(14);

    private readonly TimeSpan unnamedWhenFull = TimeSpan.FromHours(1);

    private readonly string stale = """
        for folder in "$1/build" "$1/index"; do
          [ -d "$folder" ] && find "$folder" -mindepth 1 -maxdepth 1 -mtime +1 -exec sh -c 'chmod -R u+w "$@" 2>/dev/null; rm -rf "$@"' sh {} +
        done
        [ -d "$1/fetched" ] && find "$1/fetched" -mindepth 1 -maxdepth 1 -mtime +14 -exec rm -rf {} +
        for repository in "$1"/repos/*.git; do
          [ -d "$repository" ] || continue
          find "$repository/lfs/partial" "$repository/lfs/arriving" -type f -mtime +7 -delete 2>/dev/null
          find "$repository/lfs/named" -type f -mtime +30 -delete 2>/dev/null
          find "$repository/objects/pack" -name '*.keep' -mtime +1 -delete 2>/dev/null
        done
        true
        """;

    // The states of changes that ended while nothing could remove them, and on a runner, which gets what it needs of a
    // change again, those of changes without a copy.
    private readonly string settle = """
        places='refs/updating/ refs/looking/ refs/pushed/'
        [ ! -f "$1/shallow" ] || places="$places refs/starts/ refs/sent/ refs/heads/changes/"
        git --git-dir="$1" for-each-ref --format='%(refname)' $places | while IFS= read -r name; do
          change=${name##*/}
          [ ! -f "$1/shallow" ] || [ ! -d "$2/gits/$change" ] || continue
          case $name in
            refs/updating/*) [ ! -e "$2/updates/$change" ] || continue ;;
            refs/starts/*|refs/sent/*|refs/heads/changes/*) ;;
            *) if git --git-dir="$1" show-ref --verify --quiet "refs/heads/changes/$change" && ! git --git-dir="$1" show-ref --verify --quiet "refs/merged/$change"; then continue; fi ;;
          esac
          git --git-dir="$1" update-ref -d "$name"
        done
        """;

    // Says whether a quarter of a repository or more is reached by nothing, which reads its history and so is asked once
    // a week, and only when it changed. What was set aside less than two weeks ago could not be removed yet.
    private readonly string weigh = """
        set -e
        export LC_ALL=C GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1
        note=$1/dev/weighed
        mkdir -p "$1/dev"
        [ -z "$(find "$note" -mtime -7 2>/dev/null)" ] || exit 0
        work=$(mktemp -d)
        trap 'rm -rf "$work"' EXIT
        find "$1/objects/pack" -name '*.pack' -printf '%s %p\n' | while read -r size pack; do
          [ -n "$(find "${pack%.pack}.mtimes" -mtime -14 2>/dev/null)" ] || echo "$size ${pack##*/}"
        done | sort > "$work/packs"
        git --git-dir="$1" for-each-ref > "$work/references"
        state=$(cat "$work/packs" "$work/references" | sha256sum)
        if [ "$state" != "$(cat "$note" 2>/dev/null)" ]; then
          packed=$(awk '{ sum += $1 } END { printf "%.0f", sum }' "$work/packs")
          reached=$(git --git-dir="$1" rev-list --all --objects --use-bitmap-index --disk-usage)
          if [ "$packed" -gt 0 ] && [ $(((packed - reached) * 4)) -ge "$packed" ]; then echo free; exit 0; fi
        fi
        echo "$state" > "$note"
        """;

    /// <inheritdoc />
    public async Task Tidy(SuiteSpace space, IReadOnlyDictionary<string, IReadOnlyList<string>> keep, Func<bool> isWorking, Func<string, bool> isBusy, CancellationToken cancellation = default)
    {
        await space.Machine.Shell(stale, [space.Root], cancellation);
        string[] products = [.. (await Names(space, $"{space.Root}/repos", cancellation)).Where(name => name.EndsWith(".git", StringComparison.Ordinal)).Select(name => name[..^4])];
        List<ChangeCopy> found = [];

        foreach (string change in await Names(space, $"{space.Root}/gits", cancellation))
        {
            if (await copies.Find(space, change, cancellation) is { } copy)
            {
                found.Add(copy);
            }
        }

        if (!isWorking() && !(await space.Machine.Run(new MachineCommand { Arguments = ["sh", "-c", "[ -n \"$(find \"$1\" -maxdepth 0 -mmin -1200 2>/dev/null)\" ]", "sh", $"{space.Root}/tidied"] }, cancellation)).IsSuccess)
        {
            await Collect(space, products, found, keep, cancellation);
            await space.Machine.Shell("touch \"$1\"", [$"{space.Root}/tidied"], cancellation);
        }

        await copies.Sweep(space, readDays, false, cancellation);
        await FreeIdle(space, found, isBusy, cancellation);
        await Evict(space, products, found, isWorking, isBusy, cancellation);

        // An image being built or about to be run is not yet known to be used, so images wait for a quiet suite.
        if (!isWorking())
        {
            await sandbox.Tidy(space, await Setups(space, products, found, cancellation), cancellation);
        }
    }

    private async Task<string[]> Names(SuiteSpace space, string folder, CancellationToken cancellation)
        => (await space.Machine.Shell("ls -1 \"$1\" 2>/dev/null; true", [folder], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private async Task Collect(SuiteSpace space, IReadOnlyList<string> products, IReadOnlyList<ChangeCopy> found, IReadOnlyDictionary<string, IReadOnlyList<string>> keep, CancellationToken cancellation)
    {
        using IDisposable removing = await removals.Hold(space, cancellation);
        using IDisposable held = await space.Lock(cancellation);

        foreach (string product in products)
        {
            // What was just fetched is for work that is about to start.
            if (await IsFetching(space, product, cancellation))
            {
                continue;
            }

            string repository = space.Repository(product);
            await Keep(space, repository, keep.GetValueOrDefault(product) ?? [], cancellation);
            await space.Machine.Shell(settle, [repository, space.Root], cancellation);

            await Pack(space, repository, cancellation);

            if ((await space.Machine.Shell(weigh, [repository], cancellation)).Trim().Length > 0)
            {
                await PackAnew(space, repository, found.Any(copy => copy.ProductId == product), cancellation);
            }

            await states.Sweep(space, product, unnamed, cancellation);
        }
    }

    private async Task Keep(SuiteSpace space, string repository, IReadOnlyList<string> commits, CancellationToken cancellation)
    {
        if (commits.Count == 0)
        {
            return;
        }

        string prefix = "refs/releases/";
        HashSet<string> kept = [.. (await git.Run(space, new GitCall { Directory = repository, Arguments = ["for-each-ref", "--format=%(refname)", prefix] }, cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(name => name[prefix.Length..])];

        foreach (string commit in commits.Where(commit => !kept.Contains(commit)))
        {
            await git.Try(space, new GitCall { Directory = repository, Arguments = ["update-ref", $"{prefix}{commit.AsId()}", commit] }, cancellation);
        }
    }

    // Puts together only as many packs as what is new asks for, which writes nothing when nothing is.
    private async Task Pack(SuiteSpace space, string directory, CancellationToken cancellation)
    {
        await space.Machine.Shell("[ -z \"$(find \"$1/refs\" -type f -print -quit)\" ] || git --git-dir=\"$1\" pack-refs --all", [directory], cancellation);
        await git.Run(space, new GitCall { Directory = directory, Arguments = ["repack", "--geometric=2", "-d", "-l", "-n", "--quiet"] }, cancellation);
        await git.Run(space, new GitCall { Directory = directory, Arguments = ["commit-graph", "write", "--reachable", "--split", "--no-progress"] }, cancellation);
    }

    // Packs a repository anew without what nothing reaches. A copy may still use some of that, so where there are any it
    // is only set aside, and goes once it was for two weeks.
    private async Task PackAnew(SuiteSpace space, string repository, bool isBorrowed, CancellationToken cancellation)
    {
        await git.Run(space, new GitCall { Directory = repository, Arguments = ["repack", "--cruft", $"--cruft-expiration={(isBorrowed ? "2.weeks.ago" : "now")}", "-d", "-l", "-n", "--quiet"] }, cancellation);
        await git.Run(space, new GitCall { Directory = repository, Arguments = ["commit-graph", "write", "--reachable", "--split=replace", "--no-progress"] }, cancellation);
    }

    // A copy is made again from its checkpoints when the change is next worked on.
    private async Task FreeIdle(SuiteSpace space, List<ChangeCopy> found, Func<string, bool> isBusy, CancellationToken cancellation)
    {
        string[] idle = (await space.Machine.Shell("for folder in \"$1\"/gits/*; do [ -d \"$folder\" ] && [ -n \"$(find \"$folder/dev-used\" -mtime \"+$2\" 2>/dev/null)\" ] && printf '%s\\n' \"${folder##*/}\"; done; true", [space.Root, (idleDays - 1).ToString(CultureInfo.InvariantCulture)], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string change in idle)
        {
            await Free(space, found, change, isBusy, cancellation);
        }
    }

    private async Task<bool> Free(SuiteSpace space, List<ChangeCopy> found, string change, Func<string, bool> isBusy, CancellationToken cancellation)
    {
        if (!await copies.Free(space, change, () => isBusy(change), cancellation))
        {
            return false;
        }

        await sandbox.Remove(space, change, cancellation);
        found.RemoveAll(copy => copy.ChangeId == change);
        return true;
    }

    private async Task<bool> IsFetching(SuiteSpace space, string product, CancellationToken cancellation)
        => (await space.Machine.Shell("find \"$1/fetched\" -mmin -60 2>/dev/null; true", [space.Repository(product)], cancellation)).Length > 0;

    // Idle copies go first with the large files only they use, and last what the next ones are made from, since without
    // it they are written whole again.
    private async Task Evict(SuiteSpace space, IReadOnlyList<string> products, List<ChangeCopy> found, Func<bool> isWorking, Func<string, bool> isBusy, CancellationToken cancellation)
    {
        if (await sandbox.Fill(space, cancellation) < fullShare)
        {
            return;
        }

        await copies.Sweep(space, 0, false, cancellation);
        string[] idle = (await space.Machine.Shell("for folder in \"$1\"/gits/*; do [ -d \"$folder\" ] && printf '%s %s\\n' \"$(stat -c %Y \"$folder/dev-used\" 2>/dev/null || echo 0)\" \"${folder##*/}\"; done | sort -n | cut -d' ' -f2-", [space.Root], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string change in idle)
        {
            if (await Free(space, found, change, isBusy, cancellation) && await sandbox.Fill(space, cancellation) < fullShare)
            {
                return;
            }
        }

        if (isWorking())
        {
            return;
        }

        using (await removals.Hold(space, cancellation))
        {
            foreach (string product in products)
            {
                using IDisposable held = await space.Lock(cancellation);

                if (!await IsFetching(space, product, cancellation))
                {
                    await space.Machine.Shell(settle, [space.Repository(product), space.Root], cancellation);
                    await states.Sweep(space, product, unnamedWhenFull, cancellation);
                }
            }
        }

        if (await sandbox.Fill(space, cancellation) >= fullShare)
        {
            await copies.Sweep(space, 0, true, cancellation);
        }
    }

    // What the lines' Setup scripts, and those of changes that alter them, say now.
    private async Task<IReadOnlyList<SetupUse>> Setups(SuiteSpace space, IReadOnlyList<string> products, IReadOnlyList<ChangeCopy> found, CancellationToken cancellation)
    {
        List<SetupUse> uses = [];

        foreach (string product in products)
        {
            string repository = space.Repository(product);
            Dictionary<string, string?> lines = [];
            string prefix = "refs/heads/lines/";

            foreach (string reference in (await git.Run(space, new GitCall { Directory = repository, Arguments = ["for-each-ref", "--format=%(refname)", prefix] }, cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                string commit = await repositories.Head(space, product, reference[prefix.Length..], cancellation);
                string? content = null;

                if ((await actions.Read(space, product, commit, cancellation)).Setup is { } script)
                {
                    CommandResult read = await git.Try(space, new GitCall { Directory = repository, Arguments = ["cat-file", "blob", $"{commit}:{script.AsRelativePath()}"] }, cancellation);
                    content = read.IsSuccess ? read.Output : null;
                }

                lines[reference[prefix.Length..]] = content;

                if (content is not null)
                {
                    uses.Add(new SetupUse { ProductId = product, Script = content });
                }
            }

            foreach (ChangeCopy copy in found.Where(copy => copy.ProductId == product))
            {
                if ((await actions.Read(space.Machine, copy.Folder, cancellation)).Setup is not { } script)
                {
                    continue;
                }

                CommandResult read = await space.Machine.Run(new MachineCommand { Arguments = ["cat", $"{copy.Folder}/{script.AsRelativePath()}"] }, cancellation);

                if (read.IsSuccess && read.Output != lines.GetValueOrDefault(copy.LineId))
                {
                    uses.Add(new SetupUse { ProductId = product, Script = read.Output, ChangeId = copy.ChangeId });
                }
            }

            // A product with no Setup script any longer is still one whose images are looked over.
            uses.Add(new SetupUse { ProductId = product });
        }

        return uses;
    }
}
