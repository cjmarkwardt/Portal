namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Removes what a suite keeps that nothing needs any longer.
/// </summary>
internal interface ITidier
{
    /// <summary>
    /// Removes old leftovers, git data and large files nothing reaches, Setup images no script asks for any longer, the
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
internal sealed class Tidier(ISandbox sandbox, IGit git, IRepositoryStore repositories, ICopyStore copies, IActionsReader actions) : ITidier
{
    private readonly double fullShare = 0.9;

    private readonly int idleDays = 14;

    private readonly string stale = """
        for folder in "$1/build" "$1/index"; do
          [ -d "$folder" ] && find "$folder" -mindepth 1 -maxdepth 1 -mtime +1 -exec sh -c 'chmod -R u+w "$@" 2>/dev/null; rm -rf "$@"' sh {} +
        done
        [ -d "$1/shared" ] && find "$1/shared" -mindepth 2 -maxdepth 2 -mtime +3 -exec sh -c 'chmod -R u+w "$@" 2>/dev/null; rm -rf "$@"' sh {} +
        true
        """;

    // Every step must succeed, since a list cut short would have what is still used removed.
    private readonly string sweep = """
        set -e
        store=$1; shift
        [ -d "$store" ] || exit 0
        work=$(mktemp -d)
        trap 'rm -rf "$work"' EXIT
        : > "$work/keep"
        for directory in "$@"; do
          git --git-dir="$directory" cat-file --batch-all-objects --batch-check='%(objectname) %(objecttype) %(objectsize)' > "$work/all"
          awk '$2 == "blob" && $3 > 100 && $3 < 1024 { print $1 }' "$work/all" > "$work/small"
          git --git-dir="$directory" cat-file --batch < "$work/small" > "$work/content"
          LC_ALL=C sed -n 's/^oid sha256:\([0-9a-f]\{64\}\)$/\1/p' "$work/content" >> "$work/keep"
        done
        find "$store" -type f -mtime +14 > "$work/old"
        while IFS= read -r file; do
          grep -qxF "${file##*/}" "$work/keep" || rm -f "$file"
        done < "$work/old"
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

        await FreeIdle(space, found, isBusy, cancellation);
        await Evict(space, found, isBusy, cancellation);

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
        using IDisposable held = await space.Lock(cancellation);

        foreach (string product in products)
        {
            string repository = space.Repository(product);

            foreach (string commit in keep.GetValueOrDefault(product) ?? [])
            {
                await git.Try(space, new GitCall { Directory = repository, Arguments = ["update-ref", $"refs/releases/{commit.AsId()}", commit] }, cancellation);
            }

            await git.Run(space, new GitCall { Directory = repository, Arguments = ["gc", "--quiet", "--prune=2.weeks.ago"] }, cancellation);
            List<string> directories = [repository];

            foreach (ChangeCopy copy in found.Where(copy => copy.ProductId == product))
            {
                string metadata = space.Metadata(copy.ChangeId);
                await git.Run(space, new GitCall { Directory = metadata, Arguments = ["gc", "--quiet", "--prune=2.weeks.ago"] }, cancellation);
                directories.Add(metadata);
            }

            await space.Machine.Shell(sweep, [$"{repository}/lfs/objects", .. directories], cancellation);
        }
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

    // What can be made again goes first, the longest unused of each kind first, until there is room.
    private async Task Evict(SuiteSpace space, List<ChangeCopy> found, Func<string, bool> isBusy, CancellationToken cancellation)
    {
        if (await sandbox.Fill(space, cancellation) < fullShare)
        {
            return;
        }

        string[] spare = (await space.Machine.Shell("for folder in \"$1\"/shared/*/* \"$1\"/prepared/*/*; do [ -d \"$folder\" ] && printf '%s %s\\n' \"$(stat -c %Y \"$folder\")\" \"$folder\"; done | sort -n | cut -d' ' -f2-", [space.Root], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string folder in spare)
        {
            using (await space.Lock(cancellation))
            {
                await space.Machine.Shell("chmod -R u+w \"$1\" 2>/dev/null; rm -rf \"$1\" \"$1.commit\"", [folder], cancellation);
            }

            if (await sandbox.Fill(space, cancellation) < fullShare)
            {
                return;
            }
        }

        string[] idle = (await space.Machine.Shell("for folder in \"$1\"/gits/*; do [ -d \"$folder\" ] && printf '%s %s\\n' \"$(stat -c %Y \"$folder/dev-used\" 2>/dev/null || echo 0)\" \"${folder##*/}\"; done | sort -n | cut -d' ' -f2-", [space.Root], cancellation)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        foreach (string change in idle)
        {
            if (await Free(space, found, change, isBusy, cancellation) && await sandbox.Fill(space, cancellation) < fullShare)
            {
                return;
            }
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
