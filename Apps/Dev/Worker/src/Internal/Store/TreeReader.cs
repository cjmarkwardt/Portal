namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Reads the files of states out of repositories.
/// </summary>
internal interface ITreeReader
{
    /// <summary>Lists a folder, folders first.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What to list.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The entries.</returns>
    Task<FileList> List(SuiteSpace space, ListTree request, CancellationToken cancellation = default);

    /// <summary>Reads a file.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Its content.</returns>
    Task<FileContent> Read(SuiteSpace space, ReadTreeFile request, CancellationToken cancellation = default);

    /// <summary>Finds files by name or content.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What to find.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The hits.</returns>
    Task<SearchHits> Search(SuiteSpace space, SearchTree request, CancellationToken cancellation = default);

    /// <summary>Gets what a change altered.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The files.</returns>
    Task<ChangedFiles> Diff(SuiteSpace space, DiffChange request, CancellationToken cancellation = default);

    /// <summary>Gets what a change altered as a patch.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The patch.</returns>
    Task<TextResult> Patch(SuiteSpace space, GetPatch request, CancellationToken cancellation = default);

    /// <summary>Finds the single-file C# scripts of a state.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which state.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>Their paths.</returns>
    Task<ScriptList> Scripts(SuiteSpace space, ListScripts request, CancellationToken cancellation = default);

    /// <summary>Writes the files of a state into a folder of this computer.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="tree">The state.</param>
    /// <param name="destination">The folder.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are written.</returns>
    Task Export(SuiteSpace space, TreeRef tree, string destination, CancellationToken cancellation = default);

    /// <summary>Writes the files of states into subfolders of a folder of this computer.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What to write.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The files written.</returns>
    Task<SourceManifest> Export(SuiteSpace space, ExportSources request, CancellationToken cancellation = default);

    /// <summary>Writes a zip of a state.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">What and where.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is written.</returns>
    Task Zip(SuiteSpace space, ZipTree request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="large">Keeps large files.</param>
/// <param name="repositories">The repositories.</param>
/// <param name="copies">Gives the shared copies of states.</param>
/// <param name="host">This computer.</param>
internal sealed class TreeReader(IGit git, ILargeFiles large, IRepositoryStore repositories, ICopyStore copies, IMachine host) : ITreeReader
{
    private readonly int textLimit = 500_000;

    private readonly int imageLimit = 5 * 1024 * 1024;

    private readonly int diffLimit = 200_000;

    private readonly Dictionary<string, string> images = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".bmp"] = "image/bmp",
        [".ico"] = "image/x-icon",
        [".svg"] = "image/svg+xml"
    };

    /// <inheritdoc />
    public async Task<FileList> List(SuiteSpace space, ListTree request, CancellationToken cancellation = default)
    {
        string commit = await repositories.Resolve(space, request.Tree, cancellation);
        string directory = space.Repository(request.Tree.ProductId);
        string folder = request.Path.Trim('/').Length == 0 ? "" : request.Path.AsRelativePath() + "/";
        string output = await git.Run(space, new GitCall { Directory = directory, Arguments = folder.Length == 0 ? ["ls-tree", "-l", "-z", commit] : ["ls-tree", "-l", "-z", commit, "--", folder] }, cancellation);
        IReadOnlyDictionary<string, (string Sha256, long Size)> stored = await large.List(space, directory, commit, cancellation);
        List<FileEntry> files = [];

        foreach (string entry in output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            int tab = entry.IndexOf('\t', StringComparison.Ordinal);
            string[] parts = entry[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string path = entry[(tab + 1)..];
            bool isFolder = parts[1] != "blob";
            long size = stored.TryGetValue(path, out (string Sha256, long Size) pointed) ? pointed.Size : long.TryParse(parts[3], CultureInfo.InvariantCulture, out long own) ? own : 0;
            files.Add(new FileEntry { Path = path, Name = path[(path.LastIndexOf('/') + 1)..], IsFolder = isFolder, Size = isFolder ? 0 : size });
        }

        return new FileList { Files = [.. files.OrderByDescending(file => file.IsFolder).ThenBy(file => file.Name, StringComparer.OrdinalIgnoreCase)] };
    }

    /// <inheritdoc />
    public async Task<FileContent> Read(SuiteSpace space, ReadTreeFile request, CancellationToken cancellation = default)
    {
        string commit = await repositories.Resolve(space, request.Tree, cancellation);
        string directory = space.Repository(request.Tree.ProductId);
        string path = request.Path.AsRelativePath();
        CommandResult found = await git.Try(space, new GitCall { Directory = directory, Arguments = ["cat-file", "-s", $"{commit}:{path}"] }, cancellation);

        if (!found.IsSuccess)
        {
            throw new WorkerException($"There is no file {path}.");
        }

        long size = long.Parse(found.Output.Trim(), CultureInfo.InvariantCulture);
        string source = $"{commit}:{path}";
        string? stored = null;

        if (size < 200 && large.Pointer(await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "blob", source] }, cancellation)) is { } pointed)
        {
            size = pointed.Size;
            stored = $"{space.Large}/{pointed.Sha256}";
        }

        bool isImage = images.TryGetValue(Path.GetExtension(path), out string? type);
        int limit = isImage && size <= imageLimit ? imageLimit : textLimit;
        using MemoryStream content = new();

        if (stored is null)
        {
            // Git writes all of a blob, so one larger than what is shown is not read at all.
            if (size <= imageLimit * 4)
            {
                await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "blob", source], Output = content }, cancellation);
            }
        }
        else
        {
            await space.Machine.Must(new MachineCommand { Arguments = ["head", "-c", $"{limit}", stored], Output = content }, cancellation);
        }

        ReadOnlyMemory<byte> bytes = content.GetBuffer().AsMemory(0, (int)Math.Min(content.Length, limit));
        string? image = isImage && size <= imageLimit ? $"data:{type};base64,{Convert.ToBase64String(bytes.Span)}" : null;
        return new FileContent { Path = path, Size = size, ImageUrl = image, Text = Text(bytes.Span), IsTruncated = size > bytes.Length };
    }

    /// <inheritdoc />
    public async Task<SearchHits> Search(SuiteSpace space, SearchTree request, CancellationToken cancellation = default)
    {
        string commit = await repositories.Resolve(space, request.Tree, cancellation);
        string directory = space.Repository(request.Tree.ProductId);
        List<SearchHit> hits = [];

        if (request.Query.Length == 0)
        {
            return new SearchHits();
        }

        if (!request.Contents)
        {
            string names = await git.Run(space, new GitCall { Directory = directory, Arguments = ["ls-tree", "-r", "-z", "--name-only", commit] }, cancellation);
            hits.AddRange(names.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(name => name.Contains(request.Query, StringComparison.OrdinalIgnoreCase)).Take(200).Select(name => new SearchHit { Path = name }));
            return new SearchHits { Hits = hits };
        }

        CommandResult found = await git.Try(space, new GitCall { Directory = directory, Arguments = ["grep", "-n", "-I", "-i", "-F", "-z", "-e", request.Query, commit] }, cancellation);

        foreach (Match match in Regex.Matches(found.Output, $"{Regex.Escape(commit)}:([^\0]*)\0([0-9]+)\0([^\n]*)\n").Take(200))
        {
            string text = match.Groups[3].Value.TrimEnd('\r');
            hits.Add(new SearchHit { Path = match.Groups[1].Value, Line = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture), Text = text.Length > 300 ? text[..300] : text });
        }

        return new SearchHits { Hits = hits };
    }

    /// <inheritdoc />
    public async Task<ChangedFiles> Diff(SuiteSpace space, DiffChange request, CancellationToken cancellation = default)
    {
        if (await Range(space, request.ProductId, request.ChangeId, request.LineId, cancellation) is not var (from, to))
        {
            return new ChangedFiles();
        }

        string directory = space.Repository(request.ProductId);
        Task<string> Run(params string[] arguments)
            => git.Run(space, new GitCall { Directory = directory, Arguments = ["diff", "--no-color", "--no-ext-diff", "--find-renames", .. arguments, from, to] }, cancellation);

        string[] statuses = (await Run("--name-status", "-z")).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        string[] counts = (await Run("--numstat", "-z")).Split('\0');
        string patch = await Run("--patch");
        string[] sections = Regex.Split(patch, "^(?=diff --git )", RegexOptions.Multiline).Where(section => section.Length > 0).ToArray();
        IReadOnlyDictionary<string, (string Sha256, long Size)> before = await large.List(space, directory, from, cancellation);
        IReadOnlyDictionary<string, (string Sha256, long Size)> after = await large.List(space, directory, to, cancellation);
        List<(string Status, string Path, string Old)> files = [];

        for (int index = 0; index + 1 < statuses.Length;)
        {
            char status = statuses[index++][0];
            string old = statuses[index++];
            string path = status is 'R' or 'C' ? statuses[index++] : old;
            files.Add((status switch { 'A' or 'C' => "added", 'D' => "deleted", 'R' => "renamed", _ => "modified" }, path, old));
        }

        Dictionary<string, (string Added, string Removed)> lines = [];

        for (int index = 0; index < counts.Length; index++)
        {
            string[] parts = counts[index].Split('\t');

            if (parts.Length != 3)
            {
                continue;
            }

            string path = parts[2];

            if (path.Length == 0)
            {
                path = counts[index + 2];
                index += 2;
            }

            lines[path] = (parts[0], parts[1]);
        }

        List<ChangedFile> changed = [];

        foreach (((string status, string path, string old), int index) in files.Select((file, index) => (file, index)))
        {
            (string added, string removed) = lines.GetValueOrDefault(path, ("0", "0"));
            bool binary = added == "-" || before.ContainsKey(old) || after.ContainsKey(path);
            string? diff = !binary && index < sections.Length && sections.Length == files.Count && sections[index].Length <= diffLimit ? sections[index] : null;
            changed.Add(new ChangedFile { Path = path, Status = status, IsBinary = binary, Diff = diff, Added = binary ? 0 : int.Parse(added, CultureInfo.InvariantCulture), Removed = binary ? 0 : int.Parse(removed, CultureInfo.InvariantCulture) });
        }

        return new ChangedFiles { Files = changed };
    }

    /// <inheritdoc />
    public async Task<TextResult> Patch(SuiteSpace space, GetPatch request, CancellationToken cancellation = default)
    {
        string? lineId = request.LineId ?? (await copies.Find(space, request.ChangeId, cancellation))?.LineId;

        if (await Range(space, request.ProductId, request.ChangeId, lineId, cancellation) is not var (from, to))
        {
            return new TextResult { Text = "" };
        }

        return new TextResult { Text = await git.Run(space, new GitCall { Directory = space.Repository(request.ProductId), Arguments = ["diff", "--no-color", "--no-ext-diff", "--binary", "--find-renames", from, to] }, cancellation) };
    }

    /// <inheritdoc />
    public async Task<ScriptList> Scripts(SuiteSpace space, ListScripts request, CancellationToken cancellation = default)
    {
        string commit = await repositories.Resolve(space, request.Tree, cancellation);
        string directory = space.Repository(request.Tree.ProductId);
        string[] names = (await git.Run(space, new GitCall { Directory = directory, Arguments = ["ls-tree", "-r", "-z", "--name-only", commit] }, cancellation)).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        CommandResult marked = await git.Try(space, new GitCall { Directory = directory, Arguments = ["grep", "-l", "-z", "-e", "^#:", "-e", "^#!", commit, "--", "*.cs"] }, cancellation);
        HashSet<string> directives = [.. marked.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(entry => entry[(entry.IndexOf(':', StringComparison.Ordinal) + 1)..])];
        HashSet<string> projects = [.. names.Where(name => name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).Select(Folder)];

        bool IsInProject(string path)
        {
            for (string folder = Folder(path); ; folder = Folder(folder))
            {
                if (projects.Contains(folder))
                {
                    return true;
                }

                if (folder.Length == 0)
                {
                    return false;
                }
            }
        }

        return new ScriptList { Paths = [.. names.Where(name => name.EndsWith(".cs", StringComparison.Ordinal) && (directives.Contains(name) || !IsInProject(name) || Folder(name).Split('/')[^1] is "Scripts" or "Actions"))] };
    }

    /// <inheritdoc />
    public async Task Export(SuiteSpace space, TreeRef tree, string destination, CancellationToken cancellation = default)
    {
        string commit = await repositories.Resolve(space, tree, cancellation);
        string shared;

        using (await space.Lock(cancellation))
        {
            shared = await copies.Shared(space, tree.ProductId, commit, cancellation);
        }

        await space.Machine.Pull(host, shared, destination, cancellation);
    }

    /// <inheritdoc />
    public async Task<SourceManifest> Export(SuiteSpace space, ExportSources request, CancellationToken cancellation = default)
    {
        List<SourceFile> files = [];

        foreach (TreeSource source in request.Sources)
        {
            string folder = Path.Combine(request.Destination, source.Name.AsName());
            await Export(space, source.Tree, folder, cancellation);

            foreach (string path in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                await using FileStream content = File.OpenRead(path);
                files.Add(new SourceFile
                {
                    Product = source.Name,
                    Path = Path.GetRelativePath(folder, path).Replace('\\', '/'),
                    Sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellation)),
                    Size = content.Length,
                    IsExecutable = OperatingSystem.IsLinux() && File.GetUnixFileMode(path).HasFlag(UnixFileMode.UserExecute)
                });
            }
        }

        return new SourceManifest { Files = files };
    }

    /// <inheritdoc />
    public async Task Zip(SuiteSpace space, ZipTree request, CancellationToken cancellation = default)
    {
        string temporary = Directory.CreateTempSubdirectory("dev-zip-").FullName;

        try
        {
            await Export(space, request.Tree, temporary, cancellation);
            File.Delete(request.Destination);
            await ZipFile.CreateFromDirectoryAsync(temporary, request.Destination, cancellationToken: cancellation);
        }
        finally
        {
            Directory.Delete(temporary, true);
        }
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
        CommandResult common = await git.Try(space, new GitCall { Directory = space.Repository(productId), Arguments = ["merge-base", change, line] }, cancellation);
        return (common.IsSuccess ? common.Output.Trim() : line, change);
    }

    private string? Text(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> shown = bytes[..Math.Min(bytes.Length, textLimit)];

        if (shown.Contains((byte)0))
        {
            return null;
        }

        string text = Encoding.UTF8.GetString(shown);

        // A cut through a character leaves one replacement character at the end, which does not make it binary.
        return text.AsSpan(0, Math.Max(0, text.Length - 3)).Contains('\uFFFD') ? null : text;
    }

    private string Folder(string path)
        => path.LastIndexOf('/') is >= 0 and int slash ? path[..slash] : "";
}
