namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Says what changes altered. A list is worked out once for two commits and kept, and a file's difference only when it
/// is asked for.
/// </summary>
internal interface IDifferences
{
    /// <summary>Gets the files a change altered.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The files.</returns>
    Task<ChangedFiles> List(SuiteSpace space, DiffChange request, CancellationToken cancellation = default);

    /// <summary>Gets what a change altered in one file.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The difference.</returns>
    Task<FileDiff> Read(SuiteSpace space, DiffFile request, CancellationToken cancellation = default);

    /// <summary>Gets what a change altered as a patch, without what binary files hold.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The patch, cut where it is long.</returns>
    Task<TextResult> Patch(SuiteSpace space, GetPatch request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="copies">Says which line a copy is of.</param>
internal sealed class Differences(IGit git, ILfs lfs, IRepositoryStore repositories, ICopyStore copies) : IDifferences
{
    private readonly int diffLimit = 200_000;

    // By the number of files, as a list of them is what takes memory.
    private readonly BoundedCache<IReadOnlyList<Altered>> lists = new(200_000, files => files.Count + 1);

    private readonly BoundedCache<string> parted = new(10_000, _ => 1);

    private readonly IReadOnlyList<string> options = ["--no-color", "--no-ext-diff", "--find-renames"];

    /// <inheritdoc />
    public async Task<ChangedFiles> List(SuiteSpace space, DiffChange request, CancellationToken cancellation = default)
    {
        if (await Range(space, request.ProductId, request.ChangeId, request.LineId, cancellation) is not var (from, to))
        {
            return new ChangedFiles();
        }

        string version = $"{from}..{to}";
        return version == request.Known
            ? new ChangedFiles { Version = version, IsSame = true }
            : new ChangedFiles { Version = version, Files = [.. (await Files(space, request.ProductId, from, to, cancellation)).Select(altered => altered.File)] };
    }

    /// <inheritdoc />
    public async Task<FileDiff> Read(SuiteSpace space, DiffFile request, CancellationToken cancellation = default)
    {
        if (await Range(space, request.ProductId, request.ChangeId, request.LineId, cancellation) is not var (from, to)
            || (await Files(space, request.ProductId, from, to, cancellation)).FirstOrDefault(altered => altered.File.Path == request.Path) is not { } found)
        {
            return new FileDiff();
        }

        if (found.File.IsBinary)
        {
            return new FileDiff { Version = found.File.Version };
        }

        IEnumerable<string> paths = new[] { found.Old, found.File.Path }.Distinct().Select(path => $":(literal){path}");
        GitCall call = new() { Directory = space.Repository(request.ProductId), Arguments = ["diff", .. options, from, to, "--", .. paths] };
        (string text, bool isCut) = await git.Start(space, call, diffLimit, cancellation);
        return new FileDiff { Version = found.File.Version, Text = isCut ? null : text };
    }

    /// <inheritdoc />
    public async Task<TextResult> Patch(SuiteSpace space, GetPatch request, CancellationToken cancellation = default)
    {
        string? lineId = request.LineId ?? (await copies.Find(space, request.ChangeId, cancellation))?.LineId;

        if (await Range(space, request.ProductId, request.ChangeId, lineId, cancellation) is not var (from, to))
        {
            return new TextResult { Text = "" };
        }

        (string text, bool isCut) = await git.Start(space, new GitCall { Directory = space.Repository(request.ProductId), Arguments = ["diff", .. options, from, to] }, diffLimit, cancellation);
        return new TextResult { Text = isCut ? text + "\n[The rest of the changes is left out.]" : text };
    }

    private Task<IReadOnlyList<Altered>> Files(SuiteSpace space, string productId, string from, string to, CancellationToken cancellation)
    {
        string directory = space.Repository(productId);
        return lists.Get($"{directory} {from} {to}", () => Compare(space, directory, from, to, cancellation), cancellation);
    }

    // Git tells of every file twice: first its objects and how it changed, then how many of its lines.
    private async Task<IReadOnlyList<Altered>> Compare(SuiteSpace space, string directory, string from, string to, CancellationToken cancellation)
    {
        List<(string Status, string Before, string After, string Old, string Path)> files = [];
        Dictionary<string, (string Added, string Removed)> lines = new(StringComparer.Ordinal);
        string[] about = [];
        List<string> paths = [];
        bool isCount = false;

        bool Take(string part)
        {
            if (about.Length == 0)
            {
                isCount = !part.StartsWith(':');
                about = isCount ? part.Split('\t', 3) : part.Split(' ');
                paths.Clear();

                // The count of a file that kept its name ends with it, while that of a renamed one is followed by both.
                if (isCount && about[2].Length > 0)
                {
                    lines[about[2]] = (about[0], about[1]);
                    about = [];
                }

                return true;
            }

            paths.Add(part);

            if (paths.Count < (isCount || about[4][0] is 'R' or 'C' ? 2 : 1))
            {
                return true;
            }

            if (isCount)
            {
                lines[paths[1]] = (about[0], about[1]);
            }
            else
            {
                files.Add((about[4], about[2], about[3], paths[0], paths[^1]));
            }

            about = [];
            return true;
        }

        await git.Parts(space, new GitCall { Directory = directory, Arguments = ["diff", .. options, "--raw", "--numstat", "--no-abbrev", "-z", from, to] }, "\0", Take, cancellation);
        IReadOnlyDictionary<string, LfsObject> stored = await lfs.Find(space, directory, [.. files.SelectMany(file => new[] { file.Before, file.After })], cancellation);
        List<Altered> altered = [];

        foreach ((string status, string before, string after, string old, string path) in files)
        {
            (string added, string removed) = lines.GetValueOrDefault(path, ("0", "0"));
            bool isBinary = added == "-" || stored.ContainsKey(before) || stored.ContainsKey(after);
            altered.Add(new Altered(
                new ChangedFile
                {
                    Path = path,
                    Status = status[0] switch { 'A' or 'C' => "added", 'D' => "deleted", 'R' => "renamed", _ => "modified" },
                    IsBinary = isBinary,
                    Added = isBinary ? 0 : int.Parse(added, CultureInfo.InvariantCulture),
                    Removed = isBinary ? 0 : int.Parse(removed, CultureInfo.InvariantCulture),
                    Version = $"{status[0]}{before[..16]}{after[..16]}",
                },
                old));
        }

        return altered;
    }

    // What a merged change brought to its line, or what a change altered since it parted from its line.
    private async Task<(string From, string To)?> Range(SuiteSpace space, string productId, string changeId, string? lineId, CancellationToken cancellation)
    {
        if (await repositories.Find(space, productId, $"refs/merged/{changeId.AsId()}", cancellation) is { } merged)
        {
            return (await repositories.Find(space, productId, $"{merged}^1", cancellation) ?? merged, merged);
        }

        if (lineId is null || await repositories.Find(space, productId, $"refs/heads/changes/{changeId}", cancellation) is not { } change)
        {
            return null;
        }

        string line = await repositories.Head(space, productId, lineId, cancellation);
        string directory = space.Repository(productId);
        string common = await parted.Get(
            $"{directory} {change} {line}",
            async () => await git.Try(space, new GitCall { Directory = directory, Arguments = ["merge-base", change, line] }, cancellation) is { IsSuccess: true } found ? found.Output.Trim() : line,
            cancellation);
        return (common, change);
    }

    private sealed record Altered(ChangedFile File, string Old);
}
