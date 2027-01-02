namespace Markwardt.Portal;

/// <summary>
/// Copying, checking and deleting folders of files. Links are never followed.
/// </summary>
internal interface IFileTree
{
    /// <summary>Tells whether there is anything but folders at a path or below it.</summary>
    bool HasFiles(string path);

    /// <summary>Deletes a file or a folder with everything in it.</summary>
    void Delete(string path);

    /// <summary>Removes a folder and those below it, as far as they hold nothing but folders.</summary>
    void RemoveEmpty(string folder);

    /// <summary>Tells how much room files and folders take, in bytes.</summary>
    Task<long> Size(IReadOnlyList<string> paths, CancellationToken cancellation = default);

    /// <summary>
    /// Copies files and folders into a folder, keeping permissions, times, links and hard links among them.
    /// </summary>
    Task Copy(IReadOnlyList<string> paths, string folder, CancellationToken cancellation = default);

    /// <summary>
    /// Copies entries of a folder into another, as <see cref="Copy" /> does, reading each file once. Files that are
    /// one file under several names are copied once and are one file again.
    /// </summary>
    /// <returns>What was copied, as it is copied, a folder after all that is in it. It is on the drive at the end.</returns>
    /// <exception cref="IOException">Something could not be copied, or changed meanwhile.</exception>
    IAsyncEnumerable<FileRecord> CopyRecorded(string source, string folder, IReadOnlyList<string> names, CancellationToken cancellation = default);

    /// <summary>Checks that a copy is what was recorded of it, reading every file of it from the drive once.</summary>
    /// <exception cref="IOException">Something differs.</exception>
    Task Verify(string copy, IAsyncEnumerable<FileRecord> records, CancellationToken cancellation = default);

    /// <summary>
    /// Deletes what was recorded and is still as it was then, and folders that are empty afterwards. What changed or
    /// was added since stays. Of a folder, what is in it has to be recorded before it.
    /// </summary>
    Task DeleteRecorded(string folder, IAsyncEnumerable<FileRecord> records, CancellationToken cancellation = default);

    /// <summary>Renames a file or folder, or returns <see langword="false" />, with nothing done, when that would cross drives.</summary>
    bool Rename(string from, string to);

    /// <summary>Waits until everything written to the drive of a folder is on it.</summary>
    void Flush(string folder);
}

/// <inheritdoc />
internal sealed class FileTree(ICommandRunner commands) : IFileTree
{
    // Writes to other file systems may keep times less exactly.
    private readonly long precision = TimeSpan.TicksPerSecond * 2;
    private readonly int together = 1000;

    private readonly EnumerationOptions everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <inheritdoc />
    public bool HasFiles(string path)
    {
        FileSystemInfo entry = new DirectoryInfo(path);
        if (entry.LinkTarget is not null || File.Exists(path))
        {
            return true;
        }

        return entry is DirectoryInfo { Exists: true } folder && folder.EnumerateFileSystemInfos("*", everything).Any(child => child.LinkTarget is not null || child is not DirectoryInfo || HasFiles(child.FullName));
    }

    /// <inheritdoc />
    public void Delete(string path)
    {
        DirectoryInfo folder = new(path);
        if (folder.LinkTarget is not null || !folder.Exists)
        {
            File.Delete(path);
            return;
        }

        Open(path);
        foreach (FileSystemInfo child in folder.EnumerateFileSystemInfos("*", everything))
        {
            Delete(child.FullName);
        }

        Directory.Delete(path);
    }

    /// <inheritdoc />
    public void RemoveEmpty(string folder)
    {
        DirectoryInfo info = new(folder);
        if (info.LinkTarget is not null || !info.Exists)
        {
            return;
        }

        foreach (DirectoryInfo child in info.EnumerateDirectories("*", everything).Where(child => child.LinkTarget is null).ToList())
        {
            RemoveEmpty(child.FullName);
        }

        if (!info.EnumerateFileSystemInfos("*", everything).Any())
        {
            Directory.Delete(folder);
        }
    }

    /// <inheritdoc />
    public async Task<long> Size(IReadOnlyList<string> paths, CancellationToken cancellation = default)
    {
        long size = 0;
        foreach (string[] part in paths.Chunk(200))
        {
            (int code, string output) = await commands.Run("du", ["-s", "-B1", "--", .. part], cancellation);
            if (code != 0)
            {
                throw new IOException($"The size of the data could not be read: {Short(output)}");
            }

            size += output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Sum(line => long.Parse(line.Split('\t')[0], CultureInfo.InvariantCulture));
        }

        return size;
    }

    /// <inheritdoc />
    public async Task Copy(IReadOnlyList<string> paths, string folder, CancellationToken cancellation = default)
    {
        // Hard links are kept among what one run of cp is given.
        foreach (string[] part in paths.Chunk(together))
        {
            await Run(["-a", "--", .. part, folder], cancellation);
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<FileRecord> CopyRecorded(string source, string folder, IReadOnlyList<string> names, [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        // Everything but the contents: folders, links, permissions, times, and empty files that share names as theirs do.
        foreach (string[] part in names.Chunk(together))
        {
            await Run(["-a", "--attributes-only", "--", .. part.Select(name => Path.Combine(source, name)), folder], cancellation);
        }

        Dictionary<(ulong, ulong), Shared> shared = [];
        byte[] buffer = new byte[1024 * 1024];
        Stack<Level> levels = new([new() { Inside = names.GetEnumerator() }]);
        try
        {
            while (levels.TryPeek(out Level? level))
            {
                cancellation.ThrowIfCancellationRequested();
                if (!level.Inside.MoveNext())
                {
                    levels.Pop();
                    level.Inside.Dispose();
                    if (level.Record is { } done)
                    {
                        yield return Names(Path.Combine(folder, done.Path)).Count() == level.Count ? done : throw Differs(done.Path);
                    }

                    continue;
                }

                level.Count++;
                string path = Path.Combine(level.Record?.Path ?? string.Empty, level.Inside.Current);
                string from = Path.Combine(source, path);
                string to = Path.Combine(folder, path);
                FileFacts facts = UnixFiles.Look(from) ?? throw Differs(path);
                FileFacts copy = UnixFiles.Look(to) ?? throw Differs(path);
                if (facts.Kind != copy.Kind)
                {
                    throw Differs(path);
                }

                if (facts.IsLink)
                {
                    yield return new FileRecord { Path = path, Target = new FileInfo(from).LinkTarget };
                    continue;
                }

                if (facts.Mode != copy.Mode)
                {
                    throw Unkept(path);
                }

                if (facts.IsFolder)
                {
                    levels.Push(new() { Record = new() { Path = path, IsFolder = true, Mode = facts.Mode }, Inside = Names(from).GetEnumerator() });
                    continue;
                }

                FileRecord record = new() { Path = path, Size = facts.Size, Written = facts.WrittenTicks, Mode = facts.Mode };
                if (facts.Names > 1 && IsShared(shared, facts, copy, to))
                {
                    yield return record;
                    continue;
                }

                // Nothing is read of what is empty, which also keeps a pipe from being waited on.
                yield return facts.IsFile && facts.Size > 0 ? record with { Hash = await Fill(from, to, path, facts, buffer, cancellation) } : record;
            }
        }
        finally
        {
            foreach (Level level in levels)
            {
                level.Inside.Dispose();
            }
        }

        UnixFiles.Flush(folder);
    }

    /// <inheritdoc />
    public async Task Verify(string copy, IAsyncEnumerable<FileRecord> records, CancellationToken cancellation = default)
    {
        byte[] buffer = new byte[1024 * 1024];
        await foreach (FileRecord record in records.WithCancellation(cancellation))
        {
            string path = Path.Combine(copy, record.Path);
            FileFacts? facts = UnixFiles.Look(path);
            if (facts is null || facts.IsFolder != record.IsFolder || (facts.IsLink ? new FileInfo(path).LinkTarget : null) != record.Target)
            {
                throw Differs(record.Path);
            }

            if (facts.IsLink)
            {
                continue;
            }

            if (record.Mode is { } mode && facts.Mode != mode)
            {
                throw Unkept(record.Path);
            }

            if (!facts.IsFolder && (facts.Size != record.Size || Math.Abs(facts.WrittenTicks - record.Written) > precision))
            {
                throw Differs(record.Path);
            }

            if (record.Hash is not null && await Hash(path, buffer, cancellation) != record.Hash)
            {
                throw Differs(record.Path);
            }
        }
    }

    /// <inheritdoc />
    public async Task DeleteRecorded(string folder, IAsyncEnumerable<FileRecord> records, CancellationToken cancellation = default)
    {
        await foreach (FileRecord record in records.WithCancellation(cancellation))
        {
            string path = Path.Combine(folder, record.Path);

            // A folder on the way that has become a link leads somewhere else, where nothing is deleted.
            if (ThroughLink(folder, record.Path))
            {
                continue;
            }

            FileInfo file = new(path);
            if (record.IsFolder)
            {
                if (file.LinkTarget is null && Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path, "*", everything).Any())
                {
                    Open(Path.GetDirectoryName(path)!);

                    // One a drive is mounted on stays, empty.
                    UnixFiles.Remove(path);
                }

                continue;
            }

            if (file.LinkTarget is null && !file.Exists)
            {
                continue;
            }

            bool same = record.Target is not null
                ? file.LinkTarget == record.Target
                : file.LinkTarget is null && file.Length == record.Size && Math.Abs(file.LastWriteTimeUtc.Ticks - record.Written) <= precision;
            if (!same)
            {
                continue;
            }

            Open(Path.GetDirectoryName(path)!);
            File.Delete(path);
        }
    }

    /// <inheritdoc />
    public bool Rename(string from, string to)
        => UnixFiles.Rename(from, to);

    /// <inheritdoc />
    public void Flush(string folder)
        => UnixFiles.Flush(folder);

    private async Task Run(IReadOnlyList<string> arguments, CancellationToken cancellation)
    {
        (int code, string output) = await commands.Run("cp", arguments, cancellation);
        if (code != 0)
        {
            throw new IOException($"Copying failed: {Short(output)}");
        }
    }

    // Whether a file was copied already under another name, which the copy is then a name of too.
    private bool IsShared(Dictionary<(ulong, ulong), Shared> shared, FileFacts facts, FileFacts copy, string to)
    {
        if (!shared.TryGetValue((facts.Device, facts.Number), out Shared? first))
        {
            shared[(facts.Device, facts.Number)] = new() { Number = copy.Number, Path = to, Left = facts.Names - 1 };
            return false;
        }

        // Each run of cp only knows the names it was given.
        if (copy.Number != first.Number)
        {
            string parent = Path.GetDirectoryName(to)!;
            FileFacts kept = UnixFiles.Look(parent)!;
            Open(parent);
            File.Delete(to);
            UnixFiles.Link(first.Path, to);
            File.SetUnixFileMode(parent, kept.Mode);
            UnixFiles.SetTimes(parent, kept);
        }

        if (--first.Left == 0)
        {
            shared.Remove((facts.Device, facts.Number));
        }

        return true;
    }

    // Writes the contents of a file into its empty copy, and returns their hash.
    private async Task<string> Fill(string from, string to, string path, FileFacts facts, byte[] buffer, CancellationToken cancellation)
    {
        File.SetUnixFileMode(to, facts.Mode | UnixFileMode.UserWrite);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        await using (FileStream reading = new(from, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.Asynchronous | FileOptions.SequentialScan))
        await using (FileStream writing = new(to, FileMode.Open, FileAccess.Write, FileShare.None, 0, FileOptions.Asynchronous))
        {
            int read;
            while ((read = await reading.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellation)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                size += read;

                // What is a hole in a file stays one, as the room was only checked for what it takes.
                if (facts.Room < facts.Size && !buffer.AsSpan(0, read).ContainsAnyExcept((byte)0))
                {
                    writing.Position = size;
                }
                else
                {
                    await writing.WriteAsync(buffer.AsMemory(0, read), cancellation);
                }
            }

            writing.SetLength(size);
        }

        File.SetUnixFileMode(to, facts.Mode);
        UnixFiles.SetTimes(to, facts);
        return size == facts.Size && UnixFiles.Look(from) is { } after && after.Size == facts.Size && after.Written == facts.Written
            ? Convert.ToHexStringLower(hash.GetHashAndReset())
            : throw new IOException($"{path} changed while it was copied.");
    }

    private async Task<string> Hash(string path, byte[] buffer, CancellationToken cancellation)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 0, FileOptions.Asynchronous | FileOptions.SequentialScan);
        UnixFiles.Forget(file);
        int read;
        while ((read = await file.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellation)) > 0)
        {
            hash.AppendData(buffer, 0, read);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private bool ThroughLink(string folder, string path)
    {
        for (string? parent = Path.GetDirectoryName(path); !string.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
        {
            if (new DirectoryInfo(Path.Combine(folder, parent)).LinkTarget is not null)
            {
                return true;
            }
        }

        return false;
    }

    // Some folders are kept read-only, which keeps what is in them from being deleted.
    private void Open(string folder)
    {
        UnixFileMode mode = File.GetUnixFileMode(folder);
        UnixFileMode needed = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        if ((mode & needed) != needed)
        {
            File.SetUnixFileMode(folder, mode | needed);
        }
    }

    private IEnumerable<string> Names(string folder)
        => Directory.EnumerateFileSystemEntries(folder, "*", everything).Select(path => Path.GetFileName(path));

    private IOException Differs(string path)
        => new($"The copy of {path} differs.");

    private IOException Unkept(string path)
        => new($"The drive did not keep the permissions of {path}.");

    private string Short(string output)
        => output.Trim() is { Length: > 300 } text ? $"{text[..300]}..." : output.Trim();

    // A folder being copied, or the entries copying starts with.
    private sealed class Level
    {
        public FileRecord? Record { get; init; }

        public required IEnumerator<string> Inside { get; init; }

        public int Count { get; set; }
    }

    // A file with several names, kept until the last of them was met.
    private sealed class Shared
    {
        public required ulong Number { get; init; }

        public required string Path { get; init; }

        public required uint Left { get; set; }
    }
}
