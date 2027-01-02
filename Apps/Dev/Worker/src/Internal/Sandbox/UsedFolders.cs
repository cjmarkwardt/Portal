namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The products a job only reads, none of which is removed until this is disposed.
/// </summary>
internal interface IUsedFolders : IDisposable
{
    /// <summary>Gets their folders.</summary>
    IReadOnlyList<UsedFolder> Folders { get; }
}

/// <inheritdoc />
/// <param name="folders">Their folders, by name.</param>
internal sealed class UsedFolders(IReadOnlyList<(string Name, IHeldFolder Folder)> folders) : IUsedFolders
{
    /// <inheritdoc />
    public IReadOnlyList<UsedFolder> Folders { get; } = [.. folders.Select(used => new UsedFolder { Name = used.Name, Folder = used.Folder.Folder })];

    /// <inheritdoc />
    public void Dispose()
    {
        foreach ((_, IHeldFolder folder) in folders)
        {
            folder.Dispose();
        }
    }
}
