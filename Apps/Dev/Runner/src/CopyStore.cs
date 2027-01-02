namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The folders actions run in: kept for each line run on, in which only what differs is written. What a run made stays
/// for the next one.
/// </summary>
internal interface ICopyStore
{
    /// <summary>
    /// Makes a folder of the job's key hold its files. While something runs from a folder another gets one of its own,
    /// made from it. What a run altered is put back; what it added stays, unless the job asks to start clean.
    /// </summary>
    /// <param name="client">Fetches files, signed in as whoever the job is for.</param>
    /// <param name="job">The job.</param>
    /// <param name="manifest">What the folder is to hold.</param>
    /// <param name="reporter">Told how far it is.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The copy, which is another's to use once disposed.</returns>
    Task<ICopy> Prepare(IDevClient client, RunnerJob job, SourceManifest manifest, IJobReporter? reporter = null, CancellationToken cancellation = default);

    /// <summary>Finds the folder that last ran a change, of those that ran it last of all.</summary>
    /// <param name="changeId">The change.</param>
    /// <returns>Its files of the change's product, or null where none holds what a run of the change left.</returns>
    ChangeCopy? Ran(string changeId);

    /// <summary>Removes the folders nothing was run in for long.</summary>
    void Tidy();
}

/// <summary>
/// What a folder of the store holds.
/// </summary>
internal sealed record CopyRecord
{
    /// <summary>The products, by folder.</summary>
    public Dictionary<string, CopiedProduct> Products { get; init; } = [];

    /// <summary>The change it was last run on, or null where that was none.</summary>
    public CopyRun? Ran { get; init; }
}

/// <summary>
/// The run of a change that a folder was last used for.
/// </summary>
internal sealed record CopyRun
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The change's product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The folder of that product.</summary>
    public required string ProductFolder { get; init; }

    /// <summary>When the checkpoint that was run was made.</summary>
    public DateTimeOffset? CheckpointTime { get; init; }
}

/// <summary>
/// A folder as a run of a change left it.
/// </summary>
internal sealed record ChangeCopy
{
    /// <summary>The files of the change's product.</summary>
    public required string Folder { get; init; }

    /// <summary>The state git wrote there.</summary>
    public required string Commit { get; init; }

    /// <summary>The run.</summary>
    public required CopyRun Run { get; init; }
}

/// <summary>
/// A product in a folder of the store.
/// </summary>
internal sealed record CopiedProduct
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The state its files are of.</summary>
    public string? Commit { get; init; }

    /// <summary>The large files put there, by path; git knows the others.</summary>
    public Dictionary<string, WrittenFile> Files { get; init; } = [];
}

/// <summary>
/// A large file as it was last written to a folder.
/// </summary>
internal sealed record WrittenFile
{
    /// <summary>Gets the checksum of its content.</summary>
    public required string Sha256 { get; init; }

    /// <summary>Gets its size.</summary>
    public required long Size { get; init; }

    /// <summary>Gets when it was last written, in ticks.</summary>
    public required long Modified { get; init; }
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="repositories">The products' states.</param>
/// <param name="fetcher">Fetches states.</param>
internal sealed class CopyStore(RunnerPaths paths, IRepositories repositories, IStateFetcher fetcher) : ICopyStore
{
    private readonly int idleKept = 2;

    private readonly TimeSpan kept = TimeSpan.FromDays(30);

    private readonly int atOnce = 4;

    private readonly int attempts = 4;

    private readonly Lock gate = new();

    private readonly HashSet<string> held = [];

    private readonly ConcurrentDictionary<string, SemaphoreSlim> arriving = new();

    /// <inheritdoc />
    public async Task<ICopy> Prepare(IDevClient client, RunnerJob job, SourceManifest manifest, IJobReporter? reporter = null, CancellationToken cancellation = default)
    {
        List<(SourceState Source, PlainState State)> states = [];
        IStatePlace place = repositories.Place(job.SuiteId);
        foreach (SourceState source in manifest.Sources)
        {
            await fetcher.Bring(client, job.Id, source, place, reporter, cancellation);
            states.Add((source, await repositories.Plain(job.SuiteId, source.ProductId, source.Commit, cancellation)));
        }

        string key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(job.CopyKey)))[..20];
        (string name, string? busy) = Take(key, manifest);
        try
        {
            string folder = Path.Combine(paths.Copies, name);
            string files = Path.Combine(folder, "files");
            if (busy is not null)
            {
                Clone(Path.Combine(paths.Copies, busy), folder);
            }

            reporter?.Show("Checking files");
            Directory.CreateDirectory(files);

            // What is here is no longer what any change left, until it holds this one's files.
            CopyRecord record = Load(name) with { Ran = null };
            Save(name, record);
            foreach (string gone in record.Products.Keys.Where(product => manifest.Sources.All(source => source.Name != product || source.ProductId != record.Products[product].ProductId)).ToList())
            {
                Folders.Delete(paths.Within(files, gone));
                File.Delete(paths.Within(folder, $"{gone}.index"));
                record.Products.Remove(gone);
                Save(name, record);
            }

            if (job.IsClean)
            {
                Clean(files, [.. manifest.Sources.Select(source => source.Name)]);
            }

            foreach ((SourceState source, PlainState state) in states)
            {
                await Fill(client, job, name, record, source, state, reporter, cancellation);
            }

            if (job.ChangeId is { } change)
            {
                Save(name, record with { Ran = new() { ChangeId = change, SuiteId = job.SuiteId, ProductId = job.ProductId, ProductFolder = job.ProductFolder, CheckpointTime = job.CheckpointTime } });
            }

            return new Copy(files, () => Release(key, name));
        }
        catch
        {
            lock (gate)
            {
                held.Remove(name);
            }

            throw;
        }
    }

    /// <inheritdoc />
    public ChangeCopy? Ran(string changeId)
    {
        foreach (string name in Names().OrderByDescending(LastUsed))
        {
            CopyRecord record = Load(name);
            if (record.Ran is { } run && run.ChangeId == changeId && record.Products.GetValueOrDefault(run.ProductFolder)?.Commit is { } commit)
            {
                return new() { Folder = paths.Within(Path.Combine(paths.Copies, name, "files"), run.ProductFolder), Commit = commit, Run = run };
            }
        }

        return null;
    }

    /// <inheritdoc />
    public void Tidy()
    {
        foreach (string name in Names().Where(name => LastUsed(name) < DateTime.UtcNow - kept).ToList())
        {
            Remove(name);
        }
    }

    private string Record(string name)
        => Path.Combine(paths.Copies, name, "state.json");

    private DateTime LastUsed(string name)
        => File.GetLastWriteTimeUtc(File.Exists(Record(name)) ? Record(name) : Path.Combine(paths.Copies, name));

    private IEnumerable<string> Names()
        => Directory.Exists(paths.Copies) ? Directory.GetDirectories(paths.Copies).Select(folder => Path.GetFileName(folder)) : [];

    private List<string> Of(string key)
        => [.. Names().Where(name => name == key || name.StartsWith($"{key}-", StringComparison.Ordinal))];

    // The idle folder of the key with most of the states wanted, or a new one, with the busy folder it is to start from.
    private (string Name, string? Busy) Take(string key, SourceManifest manifest)
    {
        lock (gate)
        {
            List<string> found = Of(key);
            string? name = found.Where(name => !held.Contains(name))
                .OrderByDescending(name => Load(name) is var record ? manifest.Sources.Count(source => record.Products.GetValueOrDefault(source.Name)?.Commit == source.Commit) : 0)
                .ThenByDescending(LastUsed)
                .FirstOrDefault();
            string? busy = null;
            if (name is null)
            {
                name = key;
                for (int number = 1; held.Contains(name) || found.Contains(name); number++)
                {
                    name = $"{key}-{number}";
                }

                busy = found.OrderByDescending(LastUsed).FirstOrDefault();
            }

            held.Add(name);
            return (name, busy);
        }
    }

    private void Release(string key, string name)
    {
        List<string> idle;
        lock (gate)
        {
            held.Remove(name);
            idle = [.. Of(key).Where(other => !held.Contains(other))];
        }

        if (File.Exists(Record(name)))
        {
            File.SetLastWriteTimeUtc(Record(name), DateTime.UtcNow);
        }

        foreach (string other in idle.OrderByDescending(LastUsed).Skip(idleKept))
        {
            Remove(other);
        }
    }

    private void Remove(string name)
    {
        lock (gate)
        {
            if (!held.Add(name))
            {
                return;
            }
        }

        try
        {
            Folders.Delete(Path.Combine(paths.Copies, name));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // What a program left running still holds is tried again another time.
        }
        finally
        {
            lock (gate)
            {
                held.Remove(name);
            }
        }
    }

    private async Task Fill(IDevClient client, RunnerJob job, string name, CopyRecord record, SourceState source, PlainState state, IJobReporter? reporter, CancellationToken cancellation)
    {
        string folder = paths.Within(Path.Combine(paths.Copies, name, "files"), source.Name);
        string index = paths.Within(Path.Combine(paths.Copies, name), $"{source.Name}.index");
        Directory.CreateDirectory(folder);
        CopiedProduct product = record.Products.GetValueOrDefault(source.Name) ?? new() { ProductId = source.ProductId };

        // Those gone go before git writes, as it may have a file of its own to put there.
        foreach ((string path, WrittenFile written) in product.Files.Where(file => !state.Files.ContainsKey(file.Key)).ToList())
        {
            File.Delete(paths.Within(folder, path));
            product.Files.Remove(path);
        }

        record.Products[source.Name] = product with { Commit = null };
        Save(name, record);
        await repositories.Switch(job.SuiteId, source.ProductId, state, folder, index, cancellation);
        List<(string Path, LargeFile File)> lacking = [];
        foreach ((string path, LargeFile file) in state.Files)
        {
            FileInfo found = new(paths.Within(folder, path));
            if (product.Files.GetValueOrDefault(path) is { } written && written.Sha256 == file.Id && IsUnaltered(found, written))
            {
                Mode(found.FullName, file);
            }
            else
            {
                lacking.Add((path, file));
            }
        }

        if (job.IsClean)
        {
            foreach (string other in await repositories.Others(job.SuiteId, source.ProductId, folder, index, cancellation))
            {
                string path = other.TrimEnd('/');
                if (!state.Files.ContainsKey(path))
                {
                    File.Delete(paths.Within(folder, path));
                    Folders.Delete(paths.Within(folder, path));
                }
            }

            Prune(folder);
        }

        await Large(client, job, source, folder, product, lacking, reporter, cancellation);
        record.Products[source.Name] = product with { Commit = source.Commit };
        Save(name, record);
    }

    // Each content is fetched once and goes straight to where it belongs, or is copied from another folder that has it.
    private async Task Large(IDevClient client, RunnerJob job, SourceState source, string folder, CopiedProduct product, List<(string Path, LargeFile File)> lacking, IJobReporter? reporter, CancellationToken cancellation)
    {
        IGrouping<string, (string Path, LargeFile File)>[] contents = [.. lacking.GroupBy(item => item.File.Id)];
        long total = contents.Sum(content => content.First().File.Size);
        long received = 0;
        Lock progress = new();
        void Add(long bytes)
        {
            lock (progress)
            {
                received += bytes;
                reporter?.Show($"Downloading large files: {Size(received)} of {Size(total)}", total > 0 ? (int)Math.Clamp(received * 100 / total, 0, 100) : null);
            }
        }

        await Parallel.ForEachAsync(contents, new ParallelOptions { MaxDegreeOfParallelism = atOnce, CancellationToken = cancellation }, async (content, token) =>
        {
            LargeFile file = content.First().File;
            string first = paths.Within(folder, content.First().Path);
            Clear(first);
            if (!await CopyFrom(file, first, token))
            {
                await Fetch(client, job, source, file, first, Add, token);
            }

            foreach ((string path, LargeFile wanted) in content)
            {
                string target = paths.Within(folder, path);
                if (target != first)
                {
                    Clear(target);
                    File.Copy(first, target, true);
                }

                // Build tools go by times, so what is replaced counts as altered now.
                File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
                Mode(target, wanted);
                FileInfo written = new(target);
                lock (progress)
                {
                    product.Files[path] = new() { Sha256 = file.Id, Size = written.Length, Modified = written.LastWriteTimeUtc.Ticks };
                }
            }
        });
    }

    private async Task Fetch(IDevClient client, RunnerJob job, SourceState source, LargeFile file, string target, Action<long> received, CancellationToken cancellation)
    {
        string partial = repositories.Partial(job.SuiteId, source.ProductId, file.Id);
        Directory.CreateDirectory(Path.GetDirectoryName(partial)!);
        SemaphoreSlim one = arriving.GetOrAdd(partial, _ => new(1, 1));
        await one.WaitAsync(cancellation);
        try
        {
            long had = File.Exists(partial) ? new FileInfo(partial).Length : 0;
            received(had);
            for (int attempt = 1; had < file.Size || !File.Exists(partial); attempt++)
            {
                try
                {
                    await client.Read($"{DevRoutes.RunnerLfs}{job.Id}/{source.ProductId}/{file.Id}", null, had, async (bytes, token) =>
                    {
                        await using FileStream stream = new(partial, had == 0 ? FileMode.Create : FileMode.Append);
                        await new CountedStream(bytes, received).CopyToAsync(stream, token);
                    }, cancellation);
                }
                catch (Exception exception) when (exception is IOException or HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError })
                {
                    long now = File.Exists(partial) ? new FileInfo(partial).Length : 0;
                    attempt = now > had ? 1 : attempt;
                    if (attempt >= attempts)
                    {
                        throw;
                    }

                    await Task.Delay(TimeSpan.FromSeconds(attempt), cancellation);
                }

                had = File.Exists(partial) ? new FileInfo(partial).Length : 0;
            }

            if (await Hash(partial, cancellation) != file.Id)
            {
                File.Delete(partial);
                throw new InvalidDataException($"{Path.GetFileName(target)} arrived damaged.");
            }

            File.Move(partial, target, true);
        }
        finally
        {
            one.Release();
        }
    }

    private async Task<bool> CopyFrom(LargeFile file, string target, CancellationToken cancellation)
    {
        foreach (string name in Names())
        {
            foreach ((string product, CopiedProduct copied) in Load(name).Products)
            {
                foreach ((string path, WrittenFile written) in copied.Files.Where(other => other.Value.Sha256 == file.Id))
                {
                    try
                    {
                        string holder = paths.Within(Path.Combine(paths.Copies, name, "files", product), path);
                        if (holder != target && IsUnaltered(new(holder), written))
                        {
                            File.Copy(holder, target, true);
                            if (await Hash(target, cancellation) == file.Id)
                            {
                                return true;
                            }
                        }
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        // Whatever runs there has altered it, so it is fetched instead.
                    }
                }
            }
        }

        return false;
    }

    private void Clear(string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (Directory.Exists(target) && new DirectoryInfo(target).LinkTarget is null)
        {
            Folders.Delete(target);
        }
        else
        {
            File.Delete(target);
        }
    }

    private void Mode(string target, LargeFile file)
    {
        if (!OperatingSystem.IsWindows())
        {
            UnixFileMode mode = File.GetUnixFileMode(target);
            UnixFileMode meant = file.IsExecutable ? mode | UnixFileMode.UserExecute : mode & ~(UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            if (meant != mode)
            {
                File.SetUnixFileMode(target, meant);
            }
        }
    }

    private bool IsUnaltered(FileInfo found, WrittenFile file)
        => found.Exists && found.LinkTarget is null && found.Length == file.Size && found.LastWriteTimeUtc.Ticks == file.Modified;

    // What a run put beside the products' folders goes with what it put in them.
    private void Clean(string files, IReadOnlyList<string> products)
    {
        foreach (FileSystemInfo entry in new DirectoryInfo(files).EnumerateFileSystemInfos().Where(entry => !products.Contains(entry.Name)).ToList())
        {
            if (entry is DirectoryInfo { LinkTarget: null })
            {
                Folders.Delete(entry.FullName);
            }
            else
            {
                entry.Delete();
            }
        }
    }

    private bool Prune(string folder)
    {
        bool isEmpty = true;
        foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            if (entry is DirectoryInfo { LinkTarget: null } && Prune(entry.FullName))
            {
                entry.Delete();
            }
            else
            {
                isEmpty = false;
            }
        }

        return isEmpty;
    }

    private CopyRecord Load(string name)
    {
        try
        {
            return File.Exists(Record(name)) ? JsonSerializer.Deserialize<CopyRecord>(File.ReadAllText(Record(name)), DevJson.Options) ?? new() : new();
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            // Without the record every large file is fetched again.
            return new();
        }
    }

    private void Save(string name, CopyRecord record)
    {
        string partial = $"{Record(name)}.part";
        File.WriteAllText(partial, JsonSerializer.Serialize(record, DevJson.Options));
        File.Move(partial, Record(name), true);
    }

    private string Size(long bytes)
        => bytes < 1024 * 1024 ? $"{bytes / 1024} KB" : $"{bytes / (1024 * 1024)} MB";

    private async Task<string> Hash(string file, CancellationToken cancellation)
    {
        await using FileStream stream = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
    }

    private void Clone(string from, string to)
    {
        try
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from).Where(file => !file.EndsWith(".part", StringComparison.Ordinal) && !file.EndsWith(".lock", StringComparison.Ordinal)))
            {
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
            }

            if (Directory.Exists(Path.Combine(from, "files")))
            {
                CopyTree(new DirectoryInfo(Path.Combine(from, "files")), Path.Combine(to, "files"));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // What runs there changes it under this; an empty folder is filled from the start instead.
            Folders.Delete(to);
            Directory.CreateDirectory(to);
        }
    }

    private void CopyTree(DirectoryInfo from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (FileSystemInfo entry in from.EnumerateFileSystemInfos())
        {
            string target = Path.Combine(to, entry.Name);
            if (entry.LinkTarget is { } link)
            {
                File.CreateSymbolicLink(target, link);
            }
            else if (entry is DirectoryInfo folder)
            {
                CopyTree(folder, target);
            }
            else
            {
                File.Copy(entry.FullName, target, true);
                File.SetLastWriteTimeUtc(target, entry.LastWriteTimeUtc);
            }
        }
    }
}
