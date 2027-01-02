namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// What runs of a change left on the computer the page is on, which only its runner has and only this page is shown.
/// </summary>
internal interface ILocalFiles
{
    /// <summary>Adds to what a folder of a change holds what is only on this computer.</summary>
    /// <param name="changeId">The change.</param>
    /// <param name="folder">The folder, empty for the root.</param>
    /// <param name="held">What the change holds there.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Both, folders first; only what is held where no runner here has anything.</returns>
    Task<IReadOnlyList<FileEntry>> Add(string changeId, string folder, IReadOnlyList<FileEntry> held, CancellationToken cancellation = default);

    /// <summary>Gets whether a file or folder listed is only on this computer.</summary>
    /// <param name="changeId">The change.</param>
    /// <param name="path">The file or folder.</param>
    /// <returns>Whether so.</returns>
    bool IsLocal(string changeId, string path);

    /// <summary>Looks for a file or folder that the change does not hold.</summary>
    /// <param name="changeId">The change.</param>
    /// <param name="path">The file or folder.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Whether it is on this computer.</returns>
    Task<bool> Has(string changeId, string path, CancellationToken cancellation = default);

    /// <summary>Gets whether local files listed are what an earlier checkpoint left.</summary>
    /// <param name="changeId">The change.</param>
    /// <param name="checkpoint">When its checkpoint was made.</param>
    /// <returns>Whether so.</returns>
    bool IsBehind(string changeId, DateTimeOffset? checkpoint);

    /// <summary>Reads a local file.</summary>
    /// <param name="changeId">The change.</param>
    /// <param name="path">The file.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>What is shown of it.</returns>
    /// <exception cref="DevError">The runner did not give it.</exception>
    Task<FileContent> Read(string changeId, string path, CancellationToken cancellation = default);

    /// <summary>Has the runner copy a local file into the downloads folder.</summary>
    /// <param name="changeId">The change.</param>
    /// <param name="path">The file.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The name it has there.</returns>
    /// <exception cref="DevError">The runner did not copy it.</exception>
    Task<string> Save(string changeId, string path, CancellationToken cancellation = default);

    /// <summary>Looks for a runner again, also where none was found.</summary>
    void Reset();
}

/// <inheritdoc />
/// <param name="runner">The runner of this computer.</param>
/// <param name="scripts">Says what the browser allows.</param>
internal sealed class LocalFiles(ILocalRunner runner, IDevScripts scripts) : ILocalFiles
{
    private readonly Dictionary<(string Change, string Folder), HashSet<string>> listed = [];
    private readonly Dictionary<string, DateTimeOffset?> checkpoints = [];
    private bool isFound;
    private bool isAbsent;

    /// <inheritdoc />
    public async Task<IReadOnlyList<FileEntry>> Add(string changeId, string folder, IReadOnlyList<FileEntry> held, CancellationToken cancellation = default)
    {
        if (await List(changeId, folder, cancellation) is not { } listing)
        {
            listed.Remove((changeId, folder));
            return held;
        }

        HashSet<string> names = [.. held.Select(entry => entry.Name)];
        IReadOnlyList<FileEntry> others = [.. listing.Files.Where(entry => !names.Contains(entry.Name))];
        listed[(changeId, folder)] = [.. others.Select(entry => entry.Path)];
        if (others.Count == 0)
        {
            return held;
        }

        checkpoints[changeId] = listing.CheckpointTime;
        return [.. held.Concat(others).OrderByDescending(entry => entry.IsFolder).ThenBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <inheritdoc />
    public bool IsLocal(string changeId, string path)
    {
        string[] names = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return Enumerable.Range(1, names.Length).Any(depth => listed.TryGetValue((changeId, string.Join('/', names[..(depth - 1)])), out HashSet<string>? local) && local.Contains(string.Join('/', names[..depth])));
    }

    /// <inheritdoc />
    public async Task<bool> Has(string changeId, string path, CancellationToken cancellation = default)
    {
        if (!IsLocal(changeId, path))
        {
            await Add(changeId, path.Contains('/', StringComparison.Ordinal) ? path[..path.LastIndexOf('/')] : string.Empty, [], cancellation);
        }

        return IsLocal(changeId, path);
    }

    /// <inheritdoc />
    public bool IsBehind(string changeId, DateTimeOffset? checkpoint)
        => listed.Any(folder => folder.Key.Change == changeId && folder.Value.Count > 0) && checkpoints.GetValueOrDefault(changeId) != checkpoint;

    /// <inheritdoc />
    public Task<FileContent> Read(string changeId, string path, CancellationToken cancellation = default)
        => runner.Send(new GetLocalFile { ChangeId = changeId, Path = path }, cancellation);

    /// <inheritdoc />
    public async Task<string> Save(string changeId, string path, CancellationToken cancellation = default)
        => (await runner.Send(new LocalSaveFile { ChangeId = changeId, Path = path }, cancellation)).Name;

    /// <inheritdoc />
    public void Reset()
    {
        isFound = false;
        isAbsent = false;
    }

    // Reading a change never has the browser ask whether the site may reach this computer.
    private async Task<LocalListing?> List(string changeId, string folder, CancellationToken cancellation = default)
    {
        if (isAbsent || (!isFound && !await scripts.IsLoopbackAllowed(cancellation)))
        {
            return null;
        }

        try
        {
            if (!isFound)
            {
                isFound = (await runner.Find(cancellation: cancellation)).Status is not null;
                isAbsent = !isFound;
                if (isAbsent)
                {
                    return null;
                }
            }

            return await runner.Send(new GetLocalFiles { ChangeId = changeId, Path = folder }, cancellation);
        }
        catch (DevError)
        {
            return null;
        }
    }
}
