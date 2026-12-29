namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The files of commits, served from a suite's repositories without being written anywhere.
/// </summary>
internal interface ISourceStore
{
    /// <summary>Lists the files of some states, remembering each commit's list.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">The states.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The files and where the content of each is.</returns>
    Task<SourceListing> List(SuiteSpace space, ListSources request, CancellationToken cancellation = default);

    /// <summary>Writes the content of one listed file.</summary>
    /// <param name="space">The suite.</param>
    /// <param name="request">Which content.</param>
    /// <param name="output">Where it is written.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>Whether all of it was written.</returns>
    Task<bool> Read(SuiteSpace space, ReadSource request, Stream output, CancellationToken cancellation = default);

    /// <summary>Forgets what is remembered of a suite, or of one of its products.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="productId">The product, or null for all of them.</param>
    void Forget(string suiteId, string? productId = null);
}

/// <inheritdoc />
internal sealed class SourceStore(WorkerOptions options, IGit git, ILfs lfs, IRepositoryStore repositories) : ISourceStore
{
    private readonly TimeSpan keptFor = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public async Task<SourceListing> List(SuiteSpace space, ListSources request, CancellationToken cancellation = default)
    {
        List<StoredSource> files = [];

        foreach (TreeSource source in request.Sources)
        {
            string name = source.Name.AsName();
            string commit = await repositories.Resolve(space, source.Tree, cancellation);
            IReadOnlyList<StoredSource> listed = await Commit(space, source.Tree.ProductId.AsId(), commit.AsId(), cancellation);
            files.AddRange(listed.Select(file => file with { File = file.File with { Product = name } }));
        }

        return new SourceListing { Files = files };
    }

    /// <inheritdoc />
    public async Task<bool> Read(SuiteSpace space, ReadSource request, Stream output, CancellationToken cancellation = default)
    {
        string id = request.Object.AsId();
        CommandResult result = request.IsLfs
            ? await space.Machine.Run(new MachineCommand { Arguments = ["cat", lfs.Location(space, request.ProductId.AsId(), id)], Output = output }, cancellation)
            : await git.Try(space, new GitCall { Directory = space.Repository(request.ProductId.AsId()), Arguments = ["cat-file", "blob", id], Output = output }, cancellation);
        return result.IsSuccess;
    }

    /// <inheritdoc />
    public void Forget(string suiteId, string? productId = null)
    {
        string folder = productId is null ? Folder(suiteId) : Path.Combine(Folder(suiteId), productId.AsId());

        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }

    private string Folder(string suiteId)
        => Path.Combine(Path.GetFullPath(options.Data), "lists", suiteId.AsId());

    private async Task<IReadOnlyList<StoredSource>> Commit(SuiteSpace space, string productId, string commit, CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);

        try
        {
            string folder = Path.Combine(Folder(space.Suite.Id), productId);
            string kept = Path.Combine(folder, $"{commit}.json");

            if (File.Exists(kept))
            {
                File.SetLastWriteTimeUtc(kept, DateTime.UtcNow);
                return JsonSerializer.Deserialize<SourceListing>(await File.ReadAllBytesAsync(kept, cancellation), DevJson.Options)!.Files;
            }

            Directory.CreateDirectory(folder);
            IReadOnlyList<StoredSource> files = await Read(space, productId, commit, folder, cancellation);
            await File.WriteAllBytesAsync(kept, JsonSerializer.SerializeToUtf8Bytes(new SourceListing { Files = files }, DevJson.Options), cancellation);

            foreach (string old in Directory.GetFiles(folder, "*.json").Where(file => File.GetLastWriteTimeUtc(file) < DateTime.UtcNow - keptFor))
            {
                File.Delete(old);
            }

            return files;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<IReadOnlyList<StoredSource>> Read(SuiteSpace space, string productId, string commit, string folder, CancellationToken cancellation)
    {
        string directory = space.Repository(productId);
        string tree = await git.Run(space, new GitCall { Directory = directory, Arguments = ["ls-tree", "-r", "-l", "-z", commit] }, cancellation);
        IReadOnlyDictionary<string, LfsObject> pointers = await lfs.List(space, directory, commit, cancellation);
        List<(string Path, string Blob, long Size, bool IsExecutable)> entries = [];

        foreach (string entry in tree.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            int tab = entry.IndexOf('\t', StringComparison.Ordinal);
            string[] parts = entry[..tab].Split(' ', StringSplitOptions.RemoveEmptyEntries);

            // Links and products of others are no files of this one.
            if (parts[1] == "blob" && parts[0] != "120000")
            {
                entries.Add((entry[(tab + 1)..], parts[2], long.Parse(parts[3], CultureInfo.InvariantCulture), parts[0] == "100755"));
            }
        }

        // A blob's identifier is not the checksum a download is checked by, which is kept once worked out.
        string record = Path.Combine(folder, "blobs");
        Dictionary<string, string> checksums = File.Exists(record)
            ? (await File.ReadAllLinesAsync(record, cancellation)).Select(line => line.Split(' ')).Where(parts => parts.Length == 2).GroupBy(parts => parts[0]).ToDictionary(group => group.Key, group => group.First()[1])
            : [];
        string[] unknown = [.. entries.Where(entry => !pointers.ContainsKey(entry.Path) && !checksums.ContainsKey(entry.Blob)).Select(entry => entry.Blob).Distinct()];

        if (unknown.Length > 0)
        {
            IReadOnlyList<(string Blob, string Checksum)> found = await Hash(space, directory, unknown, cancellation);
            await File.AppendAllLinesAsync(record, found.Select(item => $"{item.Blob} {item.Checksum}"), cancellation);

            foreach ((string blob, string checksum) in found)
            {
                checksums[blob] = checksum;
            }
        }

        return [.. entries.Select(entry => pointers.TryGetValue(entry.Path, out LfsObject? pointed)
            ? new StoredSource { File = new SourceFile { Product = "", Path = entry.Path, Sha256 = pointed.Id, Size = pointed.Size, IsExecutable = entry.IsExecutable }, ProductId = productId, Object = pointed.Id, IsLfs = true }
            : new StoredSource { File = new SourceFile { Product = "", Path = entry.Path, Sha256 = checksums[entry.Blob], Size = entry.Size, IsExecutable = entry.IsExecutable }, ProductId = productId, Object = entry.Blob })];
    }

    private async Task<IReadOnlyList<(string Blob, string Checksum)>> Hash(SuiteSpace space, string directory, IReadOnlyList<string> blobs, CancellationToken cancellation)
    {
        // Through a file, since what the blobs hold need not be text and may be much.
        await using FileStream content = new(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
        await git.Run(space, new GitCall { Directory = directory, Arguments = ["cat-file", "--batch"], Input = string.Concat(blobs.Select(blob => blob + "\n")), Output = content }, cancellation);
        content.Position = 0;
        List<(string Blob, string Checksum)> found = [];
        byte[] buffer = new byte[81920];
        StringBuilder header = new();

        foreach (string blob in blobs)
        {
            header.Clear();

            for (int next = content.ReadByte(); next != '\n'; next = content.ReadByte())
            {
                header.Append(next >= 0 ? (char)next : throw new WorkerException("A file of the repository cannot be read."));
            }

            long left = header.ToString().Split(' ') is [string name, "blob", string size] && name == blob
                ? long.Parse(size, CultureInfo.InvariantCulture)
                : throw new WorkerException("A file of the repository cannot be read.");
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            while (left > 0)
            {
                int count = await content.ReadAsync(buffer.AsMemory(0, (int)Math.Min(left, buffer.Length)), cancellation);
                hash.AppendData(buffer.AsSpan(0, count > 0 ? count : throw new WorkerException("A file of the repository cannot be read.")));
                left -= count;
            }

            content.ReadByte();
            found.Add((blob, Convert.ToHexStringLower(hash.GetHashAndReset())));
        }

        return found;
    }
}
