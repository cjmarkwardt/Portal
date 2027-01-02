namespace Markwardt.Portal.Tests;

/// <summary>
/// What tests of Spaces, moves and backups share.
/// </summary>
internal static class StorageActions
{
    extension(TestPortal portal)
    {
        public ISpaces Spaces => portal.Services.GetRequiredService<ISpaces>();

        public ISpaceMover Mover => portal.Services.GetRequiredService<ISpaceMover>();

        public string StorageApi => $"{portal.Url}/_portal/admin/storage";

        /// <summary>Gets the folder the fixture keeps its data in.</summary>
        public string FixtureData => Path.Combine(portal.Config.DataFolder, "apps", "fixture", "data");

        /// <summary>Defines a Space, as an admin does, and returns its identifier.</summary>
        public async Task<string> Space(Browser admin, string name, string folder)
        {
            await admin.Do($"{portal.StorageApi}/spaces", new SpaceRequest { Name = name, Path = folder });
            return (await portal.Storage(admin)).Spaces.Single(space => space.Name == name).Id;
        }

        public Task<StorageView> Storage(Browser admin)
            => admin.Read<StorageView>(portal.StorageApi);

        /// <summary>Asks for data to be given a Space.</summary>
        public Task<Reply> Assign(Browser admin, string module, string group, string space, string item = "")
            => admin.Post($"{portal.StorageApi}/assign", new AssignRequest { Module = module, Groups = [group], Item = item, Space = space });

        /// <summary>Turns maintenance mode on or off, which may be refused.</summary>
        public Task<Reply> Maintain(Browser admin, bool on, string message = "")
            => admin.Post($"{portal.Url}/_portal/admin/maintenance", new MaintenanceRequest { On = on, Message = message });
    }
}

/// <summary>
/// The real handling of files, which a test can hold up, spoil or cut off.
/// </summary>
internal sealed class TestFileTree : IFileTree
{
    private readonly FileTree real = new(new CommandRunner());

    /// <summary>Gets or sets what happens once a copy has been made; it is told where.</summary>
    public Func<string, CancellationToken, Task>? Copied { get; set; }

    /// <summary>Gets or sets what is told of each rename before it is done.</summary>
    public Action<string, string>? Renaming { get; set; }

    /// <summary>Gets or sets what says whether a rename is answered with crossing drives.</summary>
    public Func<string, bool>? Crosses { get; set; }

    /// <summary>Gets or sets a value indicating whether deleting what was moved fails.</summary>
    public bool KeepsOld { get; set; }

    public bool HasFiles(string path)
        => real.HasFiles(path);

    public void Delete(string path)
        => real.Delete(path);

    public void RemoveEmpty(string folder)
        => real.RemoveEmpty(folder);

    public Task<long> Size(IReadOnlyList<string> paths, CancellationToken cancellation = default)
        => real.Size(paths, cancellation);

    public Task Copy(IReadOnlyList<string> paths, string folder, CancellationToken cancellation = default)
        => real.Copy(paths, folder, cancellation);

    public async IAsyncEnumerable<FileRecord> CopyRecorded(string source, string folder, IReadOnlyList<string> names, [EnumeratorCancellation] CancellationToken cancellation = default)
    {
        await foreach (FileRecord record in real.CopyRecorded(source, folder, names, cancellation))
        {
            yield return record;
        }

        if (Copied is { } then)
        {
            await then(folder, cancellation);
        }
    }

    public Task Verify(string copy, IAsyncEnumerable<FileRecord> records, CancellationToken cancellation = default)
        => real.Verify(copy, records, cancellation);

    public Task DeleteRecorded(string folder, IAsyncEnumerable<FileRecord> records, CancellationToken cancellation = default)
        => KeepsOld ? throw new IOException("The test keeps the old data.") : real.DeleteRecorded(folder, records, cancellation);

    public bool Rename(string from, string to)
    {
        Renaming?.Invoke(from, to);
        return Crosses?.Invoke(from) != true && real.Rename(from, to);
    }

    public void Flush(string folder)
        => real.Flush(folder);
}

/// <summary>
/// The drives of this computer, where a test says whether two folders are on one.
/// </summary>
internal sealed class TestDrives : IDrives
{
    private readonly Drives real = new();

    /// <summary>Gets or sets a value indicating whether data is renamed rather than copied.</summary>
    public bool IsOne { get; set; }

    public long Free(string folder)
        => real.Free(folder);

    public long Size(string folder)
        => real.Size(folder);

    public string Device(string folder)
        => real.Device(folder);

    public bool CanRename(string path, string folder)
        => IsOne && real.CanRename(path, folder);

    public string Resolve(string path)
        => real.Resolve(path);
}
