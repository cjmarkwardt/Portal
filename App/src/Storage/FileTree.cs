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

    /// <summary>Checks that every one of the named entries of a folder is the same in another, byte by byte.</summary>
    /// <returns>What was checked.</returns>
    /// <exception cref="IOException">Something differs.</exception>
    Task<IReadOnlyList<FileRecord>> Verify(string source, string copy, IReadOnlyList<string> names, CancellationToken cancellation = default);

    /// <summary>
    /// Deletes what was recorded and is still as it was then, and folders that are empty afterwards. What changed or
    /// was added since stays.
    /// </summary>
    void DeleteRecorded(string folder, IReadOnlyList<FileRecord> records);
}

/// <inheritdoc />
internal sealed class FileTree(ICommandRunner commands) : IFileTree
{
    // Writes to other file systems may keep times less exactly.
    private readonly long precision = TimeSpan.TicksPerSecond * 2;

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
        foreach (string[] part in paths.Chunk(1000))
        {
            (int code, string output) = await commands.Run("cp", ["-a", "--", .. part, folder], cancellation);
            if (code != 0)
            {
                throw new IOException($"Copying failed: {Short(output)}");
            }
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FileRecord>> Verify(string source, string copy, IReadOnlyList<string> names, CancellationToken cancellation = default)
    {
        List<FileRecord> records = [];
        byte[] one = new byte[128 * 1024];
        byte[] other = new byte[128 * 1024];
        Stack<string> remaining = new(names);
        while (remaining.TryPop(out string? path))
        {
            cancellation.ThrowIfCancellationRequested();
            string from = Path.Combine(source, path);
            string to = Path.Combine(copy, path);
            FileInfo original = new(from);
            FileInfo copied = new(to);
            string? link = original.LinkTarget;
            if (link != copied.LinkTarget)
            {
                throw Differs(path);
            }

            if (link is not null)
            {
                records.Add(new FileRecord { Path = path, Target = link });
                continue;
            }

            bool isFolder = Directory.Exists(from);
            if (isFolder != Directory.Exists(to) || (!isFolder && (!original.Exists || !copied.Exists)))
            {
                throw Differs(path);
            }

            if (File.GetUnixFileMode(from) != File.GetUnixFileMode(to))
            {
                throw new IOException($"The drive did not keep the permissions of {path}.");
            }

            if (isFolder)
            {
                records.Add(new FileRecord { Path = path, IsFolder = true });
                string[] inside = Names(from);
                if (!inside.SequenceEqual(Names(to)))
                {
                    throw Differs(path);
                }

                foreach (string name in inside)
                {
                    remaining.Push(Path.Combine(path, name));
                }

                continue;
            }

            if (original.Length != copied.Length || Math.Abs(original.LastWriteTimeUtc.Ticks - copied.LastWriteTimeUtc.Ticks) > precision)
            {
                throw Differs(path);
            }

            // Nothing is read of what is empty, which also keeps a pipe from being waited on.
            if (original.Length > 0)
            {
                await using FileStream first = File.OpenRead(from);
                await using FileStream second = File.OpenRead(to);
                int read;
                while ((read = await first.ReadAtLeastAsync(one, one.Length, throwOnEndOfStream: false, cancellation)) > 0)
                {
                    int matching = await second.ReadAtLeastAsync(other.AsMemory(0, read), read, throwOnEndOfStream: false, cancellation);
                    if (matching != read || !one.AsSpan(0, read).SequenceEqual(other.AsSpan(0, read)))
                    {
                        throw Differs(path);
                    }
                }
            }

            records.Add(new FileRecord { Path = path, Size = original.Length, Written = original.LastWriteTimeUtc.Ticks });
        }

        return records;
    }

    /// <inheritdoc />
    public void DeleteRecorded(string folder, IReadOnlyList<FileRecord> records)
    {
        // What is in a folder comes before the folder itself.
        foreach (FileRecord record in records.OrderByDescending(record => record.Path.Length))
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
                    Directory.Delete(path);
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

    private string[] Names(string folder)
        => [.. new DirectoryInfo(folder).EnumerateFileSystemInfos("*", everything).Select(entry => entry.Name).Order(StringComparer.Ordinal)];

    private IOException Differs(string path)
        => new($"The copy of {path} differs.");

    private string Short(string output)
        => output.Trim() is { Length: > 300 } text ? $"{text[..300]}..." : output.Trim();
}
