namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// This computer's own repositories, one for each product, holding the states actions were run on. What differs from
/// those that are there is all that is ever fetched of a new one.
/// </summary>
internal interface IRepositories
{
    /// <summary>Gets what fetched states of a suite's products are kept in.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <returns>The place.</returns>
    IStatePlace Place(string suiteId);

    /// <summary>Gets what a run's folder is to hold of a state.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="commit">The state, which is there.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>Its files.</returns>
    Task<PlainState> Plain(string suiteId, string productId, string commit, CancellationToken cancellation = default);

    /// <summary>Has a folder hold the files of a state but the large ones, writing only those that differ or were altered, and leaving any others.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="state">The state.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="index">The file that says what git wrote there.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task that completes once it does.</returns>
    Task Switch(string suiteId, string productId, PlainState state, string folder, string index, CancellationToken cancellation = default);

    /// <summary>Lists what is in a folder that git did not write there.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="index">The file that says what git wrote there.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The paths, those of whole folders ending in a slash.</returns>
    Task<IReadOnlyList<string>> Others(string suiteId, string productId, string folder, string index, CancellationToken cancellation = default);

    /// <summary>Lists the names in a folder of a state's tree.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="tree">The tree.</param>
    /// <param name="folder">The folder, empty for the root.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The names, none where the tree has no such folder.</returns>
    Task<IReadOnlyList<string>> Entries(string suiteId, string productId, string tree, string folder, CancellationToken cancellation = default);

    /// <summary>Gets where the part of a large file that arrived is kept.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="productId">The product.</param>
    /// <param name="id">The file's checksum.</param>
    /// <returns>The file.</returns>
    string Partial(string suiteId, string productId, string id);

    /// <summary>Removes the repositories and states nothing was run on for long.</summary>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task.</returns>
    Task Tidy(CancellationToken cancellation = default);
}

/// <summary>
/// The files of a state as an action gets them, without links.
/// </summary>
internal sealed record PlainState
{
    /// <summary>The commit.</summary>
    public required string Commit { get; init; }

    /// <summary>The tree git writes out, which is without the large files.</summary>
    public required string Tree { get; init; }

    /// <summary>The large files, by path.</summary>
    public IReadOnlyDictionary<string, LargeFile> Files { get; init; } = new Dictionary<string, LargeFile>();
}

/// <summary>
/// A file the repository keeps by pointer.
/// </summary>
internal sealed record LargeFile
{
    /// <summary>The checksum of its content.</summary>
    public required string Id { get; init; }

    /// <summary>Its size.</summary>
    public required long Size { get; init; }

    /// <summary>Whether it is a program.</summary>
    public bool IsExecutable { get; init; }
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="git">Runs git.</param>
internal sealed partial class Repositories(RunnerPaths paths, IGitTool git) : IRepositories
{
    private readonly TimeSpan kept = TimeSpan.FromDays(30);

    private readonly TimeSpan partKept = TimeSpan.FromDays(7);

    private readonly int known = 64;

    // No pointer is shorter than its three lines, nor anywhere near this long.
    private readonly (int Least, int Most) pointerSize = (120, 1024);

    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new();

    /// <inheritdoc />
    public IStatePlace Place(string suiteId)
        => new LocalPlace(this, suiteId);

    /// <inheritdoc />
    public string Partial(string suiteId, string productId, string id)
        => Path.Combine(Folder(suiteId, productId), "partial", id);

    /// <inheritdoc />
    public async Task<PlainState> Plain(string suiteId, string productId, string commit, CancellationToken cancellation = default)
    {
        string repository = Folder(suiteId, productId);
        string folder = Path.Combine(repository, "plain");
        string record = Path.Combine(folder, $"{commit}.json");
        using IDisposable held = await Hold(repository, cancellation);
        if (await Load(record, cancellation) is { } made)
        {
            File.SetLastWriteTimeUtc(record, DateTime.UtcNow);
            return made;
        }

        // Worked out from the last one, of which most is the same.
        Directory.CreateDirectory(folder);
        string? last = Directory.GetFiles(folder, "*.json").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        PlainState? from = last is null ? null : await Load(last, cancellation);
        string index = Path.Combine(repository, "plain.index");
        File.Delete(index);
        File.Delete($"{index}.lock");
        Dictionary<string, LargeFile> files = from is null ? [] : new(from.Files);
        List<(string Mode, string Blob, string Path)> changes = [];
        if (from is null)
        {
            foreach (string entry in (await Run(repository, ["ls-tree", "-r", "-z", commit], cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                int tab = entry.IndexOf('\t', StringComparison.Ordinal);
                string[] facts = entry[..tab].Split(' ');
                changes.Add((facts[0], facts[2], entry[(tab + 1)..]));
            }
        }
        else
        {
            await Run(repository, ["read-tree", from.Tree], cancellation, index);
            string[] parts = (await Run(repository, ["diff-tree", "-r", "-z", "--raw", "--no-renames", "--no-abbrev", from.Commit, commit], cancellation)).Split('\0');
            for (int at = 0; at + 1 < parts.Length; at += 2)
            {
                string[] facts = parts[at].Split(' ');
                changes.Add((facts[1], facts[3], parts[at + 1]));
            }
        }

        Dictionary<string, (string Id, long Size)> pointers = await Pointers(repository, [.. changes.Where(change => IsFile(change.Mode)).Select(change => change.Blob).Distinct()], cancellation);
        StringBuilder list = new();
        foreach ((string mode, string blob, string path) in changes)
        {
            files.Remove(path);
            bool isPointer = IsFile(mode) && pointers.ContainsKey(blob);
            if (isPointer)
            {
                files[path] = new() { Id = pointers[blob].Id, Size = pointers[blob].Size, IsExecutable = mode == "100755" };
            }

            // Links are left out, as they could lead out of the folder.
            list.Append(IsFile(mode) && !isPointer ? $"{mode} {blob}\t{path}\0" : $"0 {new string('0', blob.Length)}\t{path}\0");
        }

        await Run(repository, ["update-index", "-z", "--index-info"], cancellation, index, list.ToString());
        PlainState state = new() { Commit = commit, Tree = (await Run(repository, ["write-tree"], cancellation, index)).Trim(), Files = files };
        await Run(repository, ["update-ref", $"refs/plain/{commit}", state.Tree], cancellation);
        await File.WriteAllTextAsync($"{record}.part", JsonSerializer.Serialize(state, DevJson.Options), cancellation);
        File.Move($"{record}.part", record, true);
        return state;
    }

    /// <inheritdoc />
    public async Task Switch(string suiteId, string productId, PlainState state, string folder, string index, CancellationToken cancellation = default)
    {
        string repository = Folder(suiteId, productId);

        // Left by what was stopped in the middle; a folder is one job's at a time.
        File.Delete($"{index}.lock");
        if (File.Exists(index))
        {
            await Run(repository, ["update-index", "-q", "--refresh"], cancellation, index, null, folder, true);
        }

        await Run(repository, ["read-tree", "--reset", "-u", state.Tree], cancellation, index, null, folder);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Others(string suiteId, string productId, string folder, string index, CancellationToken cancellation = default)
        => (await Run(Folder(suiteId, productId), ["ls-files", "-o", "-z"], cancellation, index, null, folder)).Split('\0', StringSplitOptions.RemoveEmptyEntries);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Entries(string suiteId, string productId, string tree, string folder, CancellationToken cancellation = default)
    {
        IReadOnlyList<string> arguments = folder.Length == 0 ? ["ls-tree", "-z", "--name-only", tree] : ["ls-tree", "-z", "--name-only", tree, "--", $"{folder}/"];
        return [.. (await Run(Folder(suiteId, productId), arguments, cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(path => path[(path.LastIndexOf('/') + 1)..])];
    }

    /// <inheritdoc />
    public async Task Tidy(CancellationToken cancellation = default)
    {
        foreach (string repository in Directory.Exists(paths.Repositories) ? Directory.GetDirectories(paths.Repositories, "*.git") : [])
        {
            using IDisposable held = await Hold(repository, cancellation);
            string plain = Path.Combine(repository, "plain");
            string[] records = Directory.Exists(plain) ? [.. Directory.GetFiles(plain, "*.json").OrderByDescending(File.GetLastWriteTimeUtc)] : [];
            if (File.GetLastWriteTimeUtc(records.FirstOrDefault() ?? Path.Combine(repository, "HEAD")) < DateTime.UtcNow - kept)
            {
                Folders.Delete(repository);
                continue;
            }

            string partial = Path.Combine(repository, "partial");
            foreach (string file in Directory.Exists(partial) ? Directory.GetFiles(partial) : [])
            {
                if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow - partKept)
                {
                    File.Delete(file);
                }
            }

            string[] old = [.. records.Skip(1).Where(record => File.GetLastWriteTimeUtc(record) < DateTime.UtcNow - kept)];
            foreach (string record in old)
            {
                string commit = Path.GetFileNameWithoutExtension(record);
                File.Delete(record);
                await Run(repository, ["update-ref", "-d", $"refs/plain/{commit}"], cancellation);
                await Run(repository, ["update-ref", "-d", $"refs/states/{commit}"], cancellation);
            }

            // Reads and writes all that is left, so only once what may go is worth it.
            if (old.Length > 0)
            {
                await Run(repository, ["repack", "-a", "-d", "-q"], cancellation);
            }
            else if (Directory.GetFiles(Path.Combine(repository, "objects", "pack"), "*.pack").Length > 20)
            {
                await Run(repository, ["repack", "--geometric=2", "-d", "-q"], cancellation);
            }
        }
    }

    [GeneratedRegex(@"^([0-9a-f]{40,64}) blob [0-9]+\nversion https://git-lfs\.github\.com/spec/v1\n(?:ext-[^\n]*\n)*oid sha256:([0-9a-f]{64})\nsize ([0-9]+)\n", RegexOptions.Multiline)]
    private static partial Regex Pointer();

    private bool IsFile(string mode)
        => mode.StartsWith("100", StringComparison.Ordinal);

    private string Folder(string suiteId, string productId)
        => paths.Within(paths.Repositories, $"{suiteId}-{productId}.git");

    private async Task<IDisposable> Hold(string repository, CancellationToken cancellation)
    {
        SemaphoreSlim gate = gates.GetOrAdd(repository, _ => new(1, 1));
        await gate.WaitAsync(cancellation);
        return new Held(gate);
    }

    private async Task<PlainState?> Load(string record, CancellationToken cancellation)
    {
        try
        {
            return File.Exists(record) ? JsonSerializer.Deserialize<PlainState>(await File.ReadAllTextAsync(record, cancellation), DevJson.Options) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<Dictionary<string, (string Id, long Size)>> Pointers(string repository, IReadOnlyList<string> blobs, CancellationToken cancellation)
    {
        Dictionary<string, (string Id, long Size)> pointers = [];
        if (blobs.Count == 0)
        {
            return pointers;
        }

        string sizes = await Run(repository, ["cat-file", "--batch-check=%(objectname) %(objectsize)"], cancellation, null, string.Concat(blobs.Select(blob => blob + "\n")));
        string[] small = [.. sizes.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split(' ')).Where(parts => long.TryParse(parts[1], CultureInfo.InvariantCulture, out long size) && size > pointerSize.Least && size < pointerSize.Most).Select(parts => parts[0])];
        if (small.Length == 0)
        {
            return pointers;
        }

        foreach (Match match in Pointer().Matches(await Run(repository, ["cat-file", "--batch"], cancellation, null, string.Concat(small.Select(blob => blob + "\n")))))
        {
            pointers[match.Groups[1].Value] = (match.Groups[2].Value, long.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture));
        }

        return pointers;
    }

    private async Task<string> Run(string repository, IReadOnlyList<string> arguments, CancellationToken cancellation, string? index = null, string? input = null, string? folder = null, bool mayFail = false)
    {
        using MemoryStream? given = input is null ? null : new(Encoding.UTF8.GetBytes(input));
        try
        {
            return await git.Run(new() { Repository = repository, Arguments = arguments, Index = index, Input = given, Folder = folder }, cancellation);
        }
        catch (IOException) when (mayFail)
        {
            return string.Empty;
        }
    }

    private async Task<StateFound> Find(string suiteId, SourceState state, CancellationToken cancellation)
    {
        string repository = Folder(suiteId, state.ProductId);
        using IDisposable held = await Hold(repository, cancellation);
        if (!File.Exists(Path.Combine(repository, "HEAD")))
        {
            Folders.Delete(repository);
            Directory.CreateDirectory(repository);
            await Run(repository, ["init", "--bare", "--quiet", "--initial-branch=main"], cancellation);

            // Files are written as they are in the repository, whatever the product's own attributes say.
            Directory.CreateDirectory(Path.Combine(repository, "info"));
            await File.WriteAllTextAsync(Path.Combine(repository, "info", "attributes"), "* -text -eol -filter -ident -working-tree-encoding\n", cancellation);
        }

        string had = await Run(repository, ["for-each-ref", "--sort=-committerdate", "--format=%(objectname)", "refs/states/"], cancellation);
        string[] commits = had.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return new() { IsPresent = commits.Contains(state.Commit), Commits = [.. commits.Take(known)] };
    }

    private async Task Take(string suiteId, SourceState state, Stream pack, CancellationToken cancellation)
    {
        string repository = Folder(suiteId, state.ProductId);

        // Marked to be kept until something refers to it, as tidying goes on beside this.
        string taken = await git.Run(new() { Repository = repository, Arguments = ["index-pack", "--stdin", "--fix-thin", "--keep"], Input = pack }, cancellation);
        using IDisposable held = await Hold(repository, cancellation);

        // Git is told that the commits before this one are left out on purpose.
        string shallow = Path.Combine(repository, "shallow");
        string[] ends = File.Exists(shallow) ? await File.ReadAllLinesAsync(shallow, cancellation) : [];
        if (!ends.Contains(state.Commit))
        {
            await File.WriteAllTextAsync($"{shallow}.new", string.Concat(ends.Append(state.Commit).Select(end => end + "\n")), cancellation);
            File.Move($"{shallow}.new", shallow, true);
        }

        await Run(repository, ["update-ref", $"refs/states/{state.Commit}", state.Commit], cancellation);
        if (taken.Split('\t') is ["keep", string name])
        {
            File.Delete(Path.Combine(repository, "objects", "pack", $"pack-{name.Trim()}.keep"));
        }
    }

    private sealed class Held(SemaphoreSlim gate) : IDisposable
    {
        public void Dispose()
            => gate.Release();
    }

    private sealed class LocalPlace(Repositories repositories, string suiteId) : IStatePlace
    {
        public Task<StateFound> Find(SourceState state, CancellationToken cancellation = default)
            => repositories.Find(suiteId, state, cancellation);

        public Task Take(SourceState state, Stream pack, CancellationToken cancellation = default)
            => repositories.Take(suiteId, state, pack, cancellation);

        public Task Take(SourceState state, LfsFile content, long offset, Stream bytes, CancellationToken cancellation = default)
            => throw new NotSupportedException("Large files go straight into the folders of runs.");
    }
}
