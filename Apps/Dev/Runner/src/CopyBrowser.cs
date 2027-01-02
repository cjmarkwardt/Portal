namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// What runs of a change left in its folder that Dev does not have, which only this computer can show. Nothing is
/// written there, and no link is followed.
/// </summary>
internal interface ICopyBrowser
{
    /// <summary>Lists what of a folder is not among the change's files.</summary>
    /// <param name="request">Which folder.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The files and folders, none where the change was not run here.</returns>
    Task<LocalListing> List(GetLocalFiles request, CancellationToken cancellation = default);

    /// <summary>Reads a file.</summary>
    /// <param name="request">Which.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What is shown of it.</returns>
    /// <exception cref="InvalidDataException">There is no such file.</exception>
    Task<FileContent> Read(GetLocalFile request, CancellationToken cancellation = default);

    /// <summary>Copies a file into the user's downloads.</summary>
    /// <param name="request">Which.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The name it has there.</returns>
    /// <exception cref="InvalidDataException">There is no such file.</exception>
    Task<LocalSaved> Save(LocalSaveFile request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="copies">The folders runs are in.</param>
/// <param name="repositories">Says what git wrote to them.</param>
internal sealed class CopyBrowser(RunnerPaths paths, ICopyStore copies, IRepositories repositories) : ICopyBrowser
{
    /// <inheritdoc />
    public async Task<LocalListing> List(GetLocalFiles request, CancellationToken cancellation = default)
    {
        string path = request.Path.Trim('/');
        if (copies.Ran(request.ChangeId) is not { } copy || Find(copy.Folder, path) is not DirectoryInfo folder)
        {
            return new();
        }

        PlainState state = await repositories.Plain(copy.Run.SuiteId, copy.Run.ProductId, copy.Commit, cancellation);
        string prefix = path.Length == 0 ? string.Empty : $"{path}/";
        HashSet<string> tracked = new(await repositories.Entries(copy.Run.SuiteId, copy.Run.ProductId, state.Tree, path, cancellation), OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        // Large files are put there beside what git writes.
        tracked.UnionWith(state.Files.Keys.Where(file => file.StartsWith(prefix, StringComparison.Ordinal)).Select(file => file[prefix.Length..].Split('/')[0]));
        EnumerationOptions all = new() { AttributesToSkip = 0, IgnoreInaccessible = true };
        IEnumerable<FileEntry> others = folder.EnumerateFileSystemInfos("*", all)
            .Where(entry => !tracked.Contains(entry.Name) && !IsLink(entry) && (entry is not DirectoryInfo within || within.EnumerateFileSystemInfos("*", all).Any()))
            .Select(entry => new FileEntry { Path = prefix + entry.Name, Name = entry.Name, IsFolder = entry is DirectoryInfo, Size = entry is FileInfo file ? file.Length : 0, IsLocal = true });
        return new() { CheckpointTime = copy.Run.CheckpointTime, Files = [.. others.OrderByDescending(entry => entry.IsFolder).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)] };
    }

    /// <inheritdoc />
    public async Task<FileContent> Read(GetLocalFile request, CancellationToken cancellation = default)
    {
        FileInfo file = Left(request.ChangeId, request.Path);
        long size = file.Length;
        byte[] bytes = new byte[FileContent.ShownBytes(file.Name, size)];
        int read = 0;

        // What says it is empty is not opened: a pipe does, and would be waited on for ever.
        if (bytes.Length > 0)
        {
            await using FileStream stream = file.OpenRead();
            read = await stream.ReadAtLeastAsync(bytes, bytes.Length, false, cancellation);
        }

        return FileContent.Shown(request.Path, size, bytes.AsSpan(0, read));
    }

    /// <inheritdoc />
    public async Task<LocalSaved> Save(LocalSaveFile request, CancellationToken cancellation = default)
    {
        FileInfo file = Left(request.ChangeId, request.Path);
        string target = paths.Download(file.Name);
        await using FileStream to = new(target, FileMode.CreateNew);
        if (file.Length > 0)
        {
            await using FileStream from = file.OpenRead();
            await from.CopyToAsync(to, cancellation);
        }

        return new() { Name = Path.GetFileName(target) };
    }

    private FileInfo Left(string changeId, string path)
        => copies.Ran(changeId) is { } copy && Find(copy.Folder, path) is FileInfo file ? file : throw new InvalidDataException($"There is no file {path}.");

    // Step by step, as a run may have put a link anywhere on the way.
    private FileSystemInfo? Find(string root, string path)
    {
        FileSystemInfo found = new DirectoryInfo(root);
        if (!found.Exists || IsLink(found))
        {
            return null;
        }

        foreach (string name in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (found is not DirectoryInfo || name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return null;
            }

            string next = Path.Combine(found.FullName, name);
            found = Directory.Exists(next) ? new DirectoryInfo(next) : new FileInfo(next);
            if (!found.Exists || IsLink(found))
            {
                return null;
            }
        }

        return found;
    }

    private bool IsLink(FileSystemInfo entry)
        => entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint);
}
