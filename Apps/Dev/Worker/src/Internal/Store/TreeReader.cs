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

    /// <summary>Writes the whole of a file, as it is; a file kept by pointer as what it points to.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which.</param>
    /// <param name="output">Where it is written.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>When it is written.</returns>
    Task Write(SuiteSpace space, ReadTreeFile request, Stream output, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="git">Runs git.</param>
/// <param name="lfs">Git LFS.</param>
/// <param name="repositories">The repositories.</param>
internal sealed class TreeReader(IGit git, ILfs lfs, IRepositoryStore repositories) : ITreeReader
{
    private readonly int textLimit = 500_000;

    private readonly int imageLimit = 5 * 1024 * 1024;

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
        List<TreeLine> lines = [];

        bool Take(string line)
        {
            lines.Add(TreeLine.Parse(line));
            return true;
        }

        await git.Parts(space, new GitCall { Directory = directory, Arguments = folder.Length == 0 ? ["ls-tree", "-l", "-z", commit] : ["ls-tree", "-l", "-z", commit, "--", folder] }, "\0", Take, cancellation);

        // Only what is as small as a pointer may be one.
        IReadOnlyDictionary<string, LfsObject> stored = await lfs.Find(space, directory, [.. lines.Where(line => line.IsFile && line.Size is > 120 and < 1024).Select(line => line.Object)], cancellation);
        IEnumerable<FileEntry> files = lines.Select(line => new FileEntry
        {
            Path = line.Path,
            Name = line.Path[(line.Path.LastIndexOf('/') + 1)..],
            IsFolder = !line.IsFile,
            Size = stored.TryGetValue(line.Object, out LfsObject? pointed) ? pointed.Size : line.Size,
        });

        return new FileList { Files = [.. files.OrderByDescending(file => file.IsFolder).ThenBy(file => file.Name, StringComparer.OrdinalIgnoreCase)] };
    }

    /// <inheritdoc />
    public async Task<FileContent> Read(SuiteSpace space, ReadTreeFile request, CancellationToken cancellation = default)
    {
        (string path, string directory, string source, long size, string? stored) = await Find(space, request, cancellation);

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
    public async Task Write(SuiteSpace space, ReadTreeFile request, Stream output, CancellationToken cancellation = default)
    {
        (_, string directory, string source, _, string? stored) = await Find(space, request, cancellation);

        if (stored is null)
        {
            await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "blob", source], Output = output }, cancellation);
        }
        else
        {
            await space.Machine.Must(new MachineCommand { Arguments = ["cat", stored], Output = output }, cancellation);
        }
    }

    // A file of a state: what git calls it, and where its content is when git holds only a pointer to it.
    private async Task<(string Path, string Directory, string Source, long Size, string? Stored)> Find(SuiteSpace space, ReadTreeFile request, CancellationToken cancellation = default)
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

        if (size < 1024 && lfs.Pointer(await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "blob", source] }, cancellation)) is { } pointed)
        {
            size = pointed.Size;
            stored = lfs.Location(space, request.Tree.ProductId, pointed.Id);
        }

        return (path, directory, source, size, stored);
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
}
