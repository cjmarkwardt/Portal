namespace Markwardt.Portal.Dev;

/// <summary>Measures what folders of a suite hold, which reads every one of their files, so only now and then.</summary>
internal interface IFolderSizes
{
    /// <summary>What folders hold, as measured in the last minutes or else now.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="parts">The folders of each part, which need not be there.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>The parts with their sizes.</returns>
    Task<IReadOnlyList<DiskPart>> Measure(string suiteId, IReadOnlyList<(string Name, IReadOnlyList<string> Folders)> parts, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class FolderSizes(TimeProvider time) : IFolderSizes
{
    private readonly TimeSpan every = TimeSpan.FromMinutes(10);
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, (DateTimeOffset Time, IReadOnlyList<DiskPart> Parts)> measured = [];

    /// <inheritdoc />
    public async Task<IReadOnlyList<DiskPart>> Measure(string suiteId, IReadOnlyList<(string Name, IReadOnlyList<string> Folders)> parts, CancellationToken cancellation = default)
    {
        // One at a time, so that whoever asks meanwhile is given what the first finds.
        await gate.WaitAsync(cancellation);
        try
        {
            foreach (string old in measured.Where(item => item.Value.Time <= time.GetUtcNow() - every).Select(item => item.Key).ToList())
            {
                measured.Remove(old);
            }

            if (!measured.TryGetValue(suiteId, out (DateTimeOffset Time, IReadOnlyList<DiskPart> Parts) known))
            {
                known.Parts = await Task.Run(() => parts.Select(part => new DiskPart { Name = part.Name, Bytes = part.Folders.Sum(folder => Size(folder, cancellation)) }).ToList(), cancellation);
                measured[suiteId] = (time.GetUtcNow(), known.Parts);
            }

            return known.Parts;
        }
        finally
        {
            gate.Release();
        }
    }

    // What a folder's files take, those shared between releases counted once for each.
    private long Size(string folder, CancellationToken cancellation)
    {
        long size = 0;
        try
        {
            if (Directory.Exists(folder))
            {
                foreach (FileInfo file in new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories))
                {
                    cancellation.ThrowIfCancellationRequested();
                    size += file.Length;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return 0;
        }

        return size;
    }
}
