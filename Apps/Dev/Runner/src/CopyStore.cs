namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The working folders of products: kept for each line and each change worked on, rewriting only what differs, and
/// fetching only contents no folder holds.
/// </summary>
internal interface ICopyStore
{
    /// <summary>
    /// Makes a folder of the job's key hold its files. While something runs from a folder another gets one of its own,
    /// cloned from it. Files a run made stay, unless the job asks to start clean.
    /// </summary>
    /// <param name="client">Fetches contents, signed in as whoever the job is for.</param>
    /// <param name="job">The job.</param>
    /// <param name="manifest">What the folder is to hold.</param>
    /// <param name="reporter">Told how far it is.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>The copy, which is another's to use once disposed.</returns>
    Task<ICopy> Prepare(IDevClient client, RunnerJob job, SourceManifest manifest, IJobReporter? reporter = null, CancellationToken cancellation = default);

    /// <summary>Removes the folders of a key that nothing runs from.</summary>
    /// <param name="copyKey">The key.</param>
    void Discard(string copyKey);
}

/// <summary>A file as it was last written to a working folder, or read from it.</summary>
internal sealed record WrittenFile
{
    /// <summary>Gets the checksum of its content.</summary>
    public required string Sha256 { get; init; }

    /// <summary>Gets its size.</summary>
    public required long Size { get; init; }

    /// <summary>Gets when it was last written, in ticks; zero where that is not known.</summary>
    public long Modified { get; init; }
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
internal sealed class CopyStore(RunnerPaths paths) : ICopyStore
{
    private readonly long largestStore = 4L * 1024 * 1024 * 1024;

    private readonly int idleKept = 2;

    // A product is mostly many small files, which one at a time spend their while on the way there and back.
    private readonly int atOnce = 8;

    private readonly int attempts = 3;

    private readonly Lock gate = new();

    private readonly HashSet<string> held = [];

    // Contents a folder being prepared still wants, which are not to be removed from under it.
    private readonly Dictionary<string, int> pinned = [];

    private bool isSwept;

    /// <inheritdoc />
    public async Task<ICopy> Prepare(IDevClient client, RunnerJob job, SourceManifest manifest, IJobReporter? reporter = null, CancellationToken cancellation = default)
    {
        Dictionary<string, SourceFile> wanted = [];
        foreach (SourceFile file in manifest.Files)
        {
            if (file.Sha256.Length != 64 || !file.Sha256.All(char.IsAsciiHexDigitLower))
            {
                throw new InvalidDataException("A checksum is not one.");
            }

            wanted[$"{file.Product}/{file.Path}"] = file;
        }

        string key = Name(job.CopyKey);
        Sweep();
        Pin(wanted.Values, 1);
        string? name = null;
        try
        {
            (name, string? busy) = Take(key, wanted);
            string folder = Path.Combine(paths.Copies, name);
            string files = Path.Combine(folder, "files");
            if (busy is not null)
            {
                Clone(Path.Combine(paths.Copies, busy), folder);
            }

            if (job.IsClean)
            {
                Empty(name);
            }

            Directory.CreateDirectory(files);
            foreach (string product in job.Folders)
            {
                Directory.CreateDirectory(paths.Within(files, product));
            }

            reporter?.Show("Checking files");
            Dictionary<string, WrittenFile> written = Load(name);
            foreach (string gone in written.Keys.Where(path => !wanted.ContainsKey(path)).ToList())
            {
                PutBack(paths.Within(files, gone), written[gone]);
                written.Remove(gone);
            }

            List<(string Path, SourceFile File, string Target)> stale = [];
            foreach ((string path, SourceFile file) in wanted)
            {
                string target = paths.Within(files, path);
                WrittenFile? known = written.GetValueOrDefault(path);
                FileInfo found = new(target);
                string? sha = null;
                if (found.Exists && found.LinkTarget is null)
                {
                    sha = known is not null && IsUnaltered(found, known) ? known.Sha256
                        : found.Length == file.Size ? await Hash(target, cancellation)
                        : null;
                }

                if (sha == file.Sha256)
                {
                    written[path] = new() { Sha256 = sha, Size = file.Size, Modified = found.LastWriteTimeUtc.Ticks };
                    continue;
                }

                if (found.Exists && known is not null)
                {
                    PutBack(target, known);
                }

                stale.Add((path, file, target));
                written[path] = new() { Sha256 = file.Sha256, Size = file.Size };
            }

            // Recorded before writing, so that a stop partway leaves nothing this does not know it put there.
            Save(name, written);
            Dictionary<string, string> elsewhere = Holdings();
            await Fetch(client, job.Id, stale.Select(item => item.File).Where(file => !File.Exists(Blob(file.Sha256)) && !elsewhere.ContainsKey(file.Sha256)), reporter, cancellation);
            foreach ((string path, SourceFile file, string target) in stale)
            {
                await Place(client, job.Id, file, target, elsewhere, cancellation);
                written[path] = new() { Sha256 = file.Sha256, Size = file.Size, Modified = File.GetLastWriteTimeUtc(target).Ticks };
            }

            if (!OperatingSystem.IsWindows())
            {
                foreach ((string path, SourceFile file) in wanted)
                {
                    string target = paths.Within(files, path);
                    UnixFileMode mode = File.GetUnixFileMode(target);
                    UnixFileMode meant = file.IsExecutable ? mode | UnixFileMode.UserExecute : mode & ~UnixFileMode.UserExecute;
                    if (meant != mode)
                    {
                        File.SetUnixFileMode(target, meant);
                    }
                }
            }

            Save(name, written);
            Pin(wanted.Values, -1);
            Trim();
            string taken = name;
            return new Copy(files, isDiscarded => Release(key, taken, isDiscarded));
        }
        catch
        {
            Pin(wanted.Values, -1);
            if (name is not null)
            {
                lock (gate)
                {
                    held.Remove(name);
                }
            }

            throw;
        }
    }

    /// <inheritdoc />
    public void Discard(string copyKey)
    {
        foreach (string name in Idle(Name(copyKey)))
        {
            Remove(name);
        }

        Trim();
    }

    private string Name(string copyKey)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(copyKey)))[..20];

    private string Blob(string sha)
        => Path.Combine(paths.Blobs, sha);

    private string Record(string name)
        => Path.Combine(paths.Copies, name, "state.json");

    private IEnumerable<string> Folders()
        => Directory.Exists(paths.Copies) ? Directory.GetDirectories(paths.Copies).Select(folder => Path.GetFileName(folder)) : [];

    private List<string> Of(string key)
        => [.. Folders().Where(name => name == key || name.StartsWith($"{key}-", StringComparison.Ordinal))];

    private List<string> Idle(string key)
    {
        lock (gate)
        {
            return [.. Of(key).Where(name => !held.Contains(name))];
        }
    }

    // The idle folder of the key that differs least, or a new one, with the busy folder it is to start from.
    private (string Name, string? Busy) Take(string key, Dictionary<string, SourceFile> wanted)
    {
        lock (gate)
        {
            List<string> found = Of(key);
            string? name = found.Where(name => !held.Contains(name))
                .OrderBy(name => Differences(Load(name), wanted))
                .ThenByDescending(name => File.GetLastWriteTimeUtc(Record(name)))
                .FirstOrDefault();
            string? busy = null;
            if (name is null)
            {
                name = key;
                for (int number = 1; held.Contains(name) || found.Contains(name); number++)
                {
                    name = $"{key}-{number}";
                }

                busy = found.OrderByDescending(other => File.GetLastWriteTimeUtc(Record(other))).FirstOrDefault();
            }

            held.Add(name);
            return (name, busy);
        }
    }

    private int Differences(Dictionary<string, WrittenFile> written, Dictionary<string, SourceFile> wanted)
        => wanted.Count(file => written.GetValueOrDefault(file.Key)?.Sha256 != file.Value.Sha256) + written.Keys.Count(path => !wanted.ContainsKey(path));

    private void Release(string key, string name, bool isDiscarded)
    {
        lock (gate)
        {
            held.Remove(name);
        }

        if (isDiscarded)
        {
            Remove(name);
        }
        else
        {
            if (File.Exists(Record(name)))
            {
                File.SetLastWriteTimeUtc(Record(name), DateTime.UtcNow);
            }

            foreach (string idle in Idle(key).OrderByDescending(other => File.GetLastWriteTimeUtc(Record(other))).Skip(idleKept))
            {
                Remove(idle);
            }
        }

        Trim();
    }

    // Folders of an earlier version of the runner kept no record to go by; what they held is still in the store.
    private void Sweep()
    {
        lock (gate)
        {
            if (isSwept)
            {
                return;
            }

            isSwept = true;
            foreach (string name in Folders().Where(name => File.Exists(Path.Combine(paths.Copies, name, "manifest.json")) && !File.Exists(Record(name))))
            {
                Delete(Path.Combine(paths.Copies, name));
            }
        }
    }

    private void Empty(string name)
    {
        string files = Path.Combine(paths.Copies, name, "files");
        foreach ((string path, WrittenFile file) in Load(name))
        {
            PutBack(paths.Within(files, path), file);
        }

        Delete(files);

        // A folder that was never used has no record, nor is there a folder to delete it from.
        if (File.Exists(Record(name)))
        {
            File.Delete(Record(name));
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
            Empty(name);
            Delete(Path.Combine(paths.Copies, name));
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

    // A file no longer meant to be here serves again from the store when it is still what was written.
    private void PutBack(string target, WrittenFile file)
    {
        FileInfo found = new(target);
        if (!found.Exists)
        {
            return;
        }

        if (IsUnaltered(found, file) && !File.Exists(Blob(file.Sha256)))
        {
            Directory.CreateDirectory(paths.Blobs);
            File.Move(target, Blob(file.Sha256), true);
        }
        else
        {
            File.Delete(target);
        }
    }

    private bool IsUnaltered(FileInfo found, WrittenFile file)
        => found.LinkTarget is null && file.Modified != 0 && found.Length == file.Size && found.LastWriteTimeUtc.Ticks == file.Modified;

    private Dictionary<string, WrittenFile> Load(string name)
    {
        try
        {
            return File.Exists(Record(name)) ? JsonSerializer.Deserialize<Dictionary<string, WrittenFile>>(File.ReadAllText(Record(name)), DevJson.Options) ?? [] : [];
        }
        catch (Exception exception) when (exception is IOException or JsonException)
        {
            // Without the record every file is read again.
            return [];
        }
    }

    private void Save(string name, Dictionary<string, WrittenFile> written)
    {
        string partial = $"{Record(name)}.part";
        File.WriteAllText(partial, JsonSerializer.Serialize(written, DevJson.Options));
        File.Move(partial, Record(name), true);
    }

    // Where each content can be copied from among the working folders.
    private Dictionary<string, string> Holdings()
    {
        Dictionary<string, string> found = [];
        foreach (string name in Folders())
        {
            string files = Path.Combine(paths.Copies, name, "files");
            foreach ((string path, WrittenFile file) in Load(name))
            {
                if (!found.ContainsKey(file.Sha256))
                {
                    string target = paths.Within(files, path);
                    FileInfo there = new(target);
                    if (there.Exists && IsUnaltered(there, file))
                    {
                        found[file.Sha256] = target;
                    }
                }
            }
        }

        return found;
    }

    private async Task Place(IDevClient client, string jobId, SourceFile file, string target, Dictionary<string, string> elsewhere, CancellationToken cancellation)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (new FileInfo(target).LinkTarget is not null)
        {
            File.Delete(target);
        }

        bool isPlaced = false;
        if (!File.Exists(Blob(file.Sha256)) && elsewhere.TryGetValue(file.Sha256, out string? holder))
        {
            try
            {
                File.Copy(holder, target, true);
                isPlaced = await Hash(target, cancellation) == file.Sha256;
            }
            catch (IOException)
            {
                // Whatever runs there has altered it, so it is fetched instead.
            }
        }

        if (!isPlaced)
        {
            await Fetch(client, jobId, File.Exists(Blob(file.Sha256)) ? [] : [file], null, cancellation);
            File.Copy(Blob(file.Sha256), target, true);
        }

        // Build tools go by times, so what is replaced counts as altered now, also when it goes back to what it was.
        File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
    }

    // Contents not yet in the store, several at once; what has arrived stays for another run if this one stops.
    private async Task Fetch(IDevClient client, string jobId, IEnumerable<SourceFile> files, IJobReporter? reporter, CancellationToken cancellation)
    {
        List<SourceFile> missing = [.. files.DistinctBy(file => file.Sha256)];
        if (missing.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(paths.Blobs);
        long total = missing.Sum(file => file.Size);
        long received = 0;
        int done = 0;
        Lock progress = new();
        void Add(long bytes, int count)
        {
            lock (progress)
            {
                received += bytes;
                done += count;
                reporter?.Show($"Downloading files: {done} of {missing.Count}, {Size(received)} of {Size(total)}", total > 0 ? (int)Math.Min(100, received * 100 / total) : null);
            }
        }

        Add(0, 0);
        await Parallel.ForEachAsync(missing, new ParallelOptions { MaxDegreeOfParallelism = atOnce, CancellationToken = cancellation }, async (file, token) =>
        {
            await Download(client, jobId, file, bytes => Add(bytes, 0), token);
            Add(0, 1);
        });
    }

    private async Task Download(IDevClient client, string jobId, SourceFile file, Action<long> received, CancellationToken cancellation)
    {
        string blob = Blob(file.Sha256);
        string partial = $"{blob}.{Guid.NewGuid():N}.part";
        try
        {
            for (int attempt = 1; ; attempt++)
            {
                long arrived = 0;
                try
                {
                    await client.Download(
                        jobId,
                        file.Sha256,
                        partial,
                        bytes =>
                        {
                            arrived += bytes;
                            received(bytes);
                        },
                        cancellation);
                    break;
                }
                catch (Exception exception) when (attempt < attempts && exception is IOException or HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError })
                {
                    received(-arrived);
                    await Task.Delay(TimeSpan.FromSeconds(attempt), cancellation);
                }
            }

            if (await Hash(partial, cancellation) != file.Sha256)
            {
                throw new InvalidDataException($"{file.Path} arrived damaged.");
            }

            File.Move(partial, blob, true);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    private string Size(long bytes)
        => bytes < 1024 * 1024 ? $"{bytes / 1024} KB" : $"{bytes / (1024 * 1024)} MB";

    private async Task<string> Hash(string file, CancellationToken cancellation)
    {
        await using FileStream stream = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation));
    }

    private void Pin(IEnumerable<SourceFile> files, int by)
    {
        lock (gate)
        {
            foreach (SourceFile file in files)
            {
                int count = pinned.GetValueOrDefault(file.Sha256) + by;
                if (count > 0)
                {
                    pinned[file.Sha256] = count;
                }
                else
                {
                    pinned.Remove(file.Sha256);
                }
            }
        }
    }

    // The store holds nothing a working folder holds. Of the rest, which can all be fetched again, the longest unused
    // goes first once it is large.
    private void Trim()
    {
        lock (gate)
        {
            if (!Directory.Exists(paths.Blobs))
            {
                return;
            }

            Dictionary<string, string> holdings = Holdings();
            long total = 0;
            foreach (FileInfo blob in new DirectoryInfo(paths.Blobs).GetFiles().Where(file => !file.Name.EndsWith(".part", StringComparison.Ordinal) && !pinned.ContainsKey(file.Name)).OrderByDescending(file => file.LastAccessTimeUtc))
            {
                total += blob.Length;
                if (holdings.ContainsKey(blob.Name) || total > largestStore)
                {
                    blob.Delete();
                }
            }
        }
    }

    private void Clone(string from, string to)
    {
        try
        {
            Directory.CreateDirectory(to);
            string record = Path.Combine(from, "state.json");
            if (File.Exists(record))
            {
                File.Copy(record, Path.Combine(to, "state.json"), true);
            }

            if (Directory.Exists(Path.Combine(from, "files")))
            {
                CopyTree(new DirectoryInfo(Path.Combine(from, "files")), Path.Combine(to, "files"));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // What runs there changes it under this; an empty folder is filled from the start instead.
            Delete(to);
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

    private void Delete(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }
}
