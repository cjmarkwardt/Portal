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

    public async Task Copy(IReadOnlyList<string> paths, string folder, CancellationToken cancellation = default)
    {
        await real.Copy(paths, folder, cancellation);
        if (Copied is { } then)
        {
            await then(folder, cancellation);
        }
    }

    public Task<IReadOnlyList<FileRecord>> Verify(string source, string copy, IReadOnlyList<string> names, CancellationToken cancellation = default)
        => real.Verify(source, copy, names, cancellation);

    public void DeleteRecorded(string folder, IReadOnlyList<FileRecord> records)
    {
        if (KeepsOld)
        {
            throw new IOException("The test keeps the old data.");
        }

        real.DeleteRecorded(folder, records);
    }
}
