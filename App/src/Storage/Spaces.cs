namespace Markwardt.Portal;

/// <summary>
/// The Spaces admins define, what each data group and item is given, and the folders that follow from it. Data is
/// kept in <c>space/module/group</c>, an item's in <c>space/module/group/item</c>.
/// </summary>
internal interface ISpaces
{
    /// <summary>Gets the Spaces, the one that is always there first.</summary>
    IReadOnlyList<Space> All { get; }

    /// <summary>Gets the data groups of the portal and its modules.</summary>
    IReadOnlyList<DataGroup> Groups { get; }

    /// <summary>Gets the free room, in gigabytes, below which nothing new and large goes to a Space.</summary>
    int Minimum { get; }

    /// <summary>Reads the Spaces and what is given to them.</summary>
    Task Load(CancellationToken cancellation = default);

    /// <summary>Finds a Space.</summary>
    Space? Find(string id);

    /// <summary>Tells whether the folder of a Space is there, which one on a drive not mounted is not.</summary>
    bool IsReachable(Space space);

    /// <summary>
    /// Gets what was chosen for a group or item: a Space, empty for none or for that of the group, or
    /// <see langword="null" /> when nothing ever was.
    /// </summary>
    string? Choice(SpaceKey key);

    /// <summary>Gets the items of a group that have a choice of their own.</summary>
    IReadOnlyList<string> ChosenItems(string app, string group);

    /// <summary>Gets the Space a group or item is in, or <see langword="null" /> when it has none.</summary>
    Space? Of(SpaceKey key);

    /// <summary>Gets the folder of a group in a Space, without making it.</summary>
    string GroupFolder(Space space, string app, string group);

    /// <summary>Gets the folder of a group or item, making it, or <see langword="null" /> when it has no Space.</summary>
    /// <exception cref="PortalSpaceException">The Space cannot be reached, or its data is being moved.</exception>
    string? Folder(SpaceKey key);

    /// <summary>Lists the items of a group found in any Space.</summary>
    /// <exception cref="PortalSpaceException">A Space that holds some cannot be reached.</exception>
    Task<IReadOnlyList<string>> Items(string app, string group, CancellationToken cancellation = default);

    /// <summary>Checks that the Space of a group or item has the minimum free after what is to come.</summary>
    /// <exception cref="PortalSpaceException">It has not, or cannot be reached.</exception>
    void CheckRoom(SpaceKey key, long incoming = 0);

    /// <summary>Gets what is wrong with the Space of a group or item, or <see langword="null" />.</summary>
    string? Warning(SpaceKey key, SpaceKey? other = null);

    /// <summary>Sets the minimum free room.</summary>
    Task SetMinimum(int gigabytes, CancellationToken cancellation = default);

    /// <summary>Defines a Space, or returns the commands to run first when the portal cannot write to the folder.</summary>
    /// <exception cref="PortalException">The name or folder cannot be used.</exception>
    Task<string?> Add(string name, string path, CancellationToken cancellation = default);

    /// <summary>Removes a Space that nothing is given to or kept in. Nothing of anyone's is deleted.</summary>
    /// <exception cref="PortalException">Something is.</exception>
    Task Remove(string id, CancellationToken cancellation = default);

    /// <summary>Saves choices, together with other statements, so that all or none take effect.</summary>
    Task Choose(IReadOnlyList<(SpaceKey Key, string Space)> choices, IReadOnlyList<(string Sql, IReadOnlyList<(string Name, object? Value)> Parameters)>? also = null, CancellationToken cancellation = default);

    /// <summary>Keeps folders from being handed out while their data moves.</summary>
    void Hold(IReadOnlyList<SpaceKey> keys);

    /// <summary>Hands folders out again.</summary>
    void Release();
}

/// <inheritdoc />
internal sealed class Spaces : ISpaces
{
    private readonly IDatabase database;
    private readonly ISettingsStore settings;
    private readonly IDrives drives;
    private readonly IFolderAccess access;
    private readonly IFileTree tree;
    private readonly PortalConfig config;
    private readonly TimeProvider time;
    private readonly IReadOnlyList<DataGroup> groups;
    private readonly ConcurrentDictionary<string, Space> spaces = new();
    private readonly ConcurrentDictionary<SpaceKey, string> choices = new();
    private readonly SemaphoreSlim changing = new(1, 1);
    private readonly string minimumSetting = "spaces.minimum";
    private readonly UnixFileMode own = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private volatile IReadOnlyList<SpaceKey> held = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Spaces" /> class.
    /// </summary>
    public Spaces(IDatabase database, ISettingsStore settings, IModuleCatalog catalog, IDrives drives, IFolderAccess access, IFileTree tree, PortalConfig config, TimeProvider time)
    {
        this.database = database;
        this.settings = settings;
        this.drives = drives;
        this.access = access;
        this.tree = tree;
        this.config = config;
        this.time = time;
        groups =
        [
            new() { App = PortalData.App, AppName = "Portal", Id = PortalData.Messages, Name = "Message Files" },
            new() { App = PortalData.App, AppName = "Portal", Id = PortalData.Backups, Name = "Backups", IsOptional = true },
            .. catalog.Modules.SelectMany(module => module.Manifest.DataGroups.Select(group => new DataGroup { App = module.Id, AppName = module.Manifest.Name, Id = group.Id, Name = group.Name, IsOptional = group.IsOptional })),
        ];
    }

    /// <inheritdoc />
    public IReadOnlyList<Space> All => [Default, .. spaces.Values.Where(space => !space.IsRemoved).OrderBy(space => space.Name, StringComparer.OrdinalIgnoreCase)];

    /// <inheritdoc />
    public IReadOnlyList<DataGroup> Groups => groups;

    /// <inheritdoc />
    public int Minimum { get; private set; } = 5;

    private Space Default => new() { Id = PortalData.DefaultSpace, Name = "Default", Path = Path.Combine(config.DataFolder, "spaces") };

    /// <inheritdoc />
    public async Task Load(CancellationToken cancellation = default)
    {
        IReadOnlyList<Space> found = await database.Query(
            "SELECT id, name, path, removed FROM spaces",
            row => new Space { Id = row.GetString(0), Name = row.GetString(1), Path = row.GetString(2), IsRemoved = row.GetBoolean(3) },
            cancellation: cancellation);
        IReadOnlyList<(SpaceKey Key, string Space)> chosen = await database.Query(
            "SELECT app_id, grp, item, space_id FROM space_assignments",
            row => (new SpaceKey(row.GetString(0), row.GetString(1), row.GetString(2)), row.GetString(3)),
            cancellation: cancellation);
        spaces.Clear();
        choices.Clear();
        foreach (Space space in found)
        {
            spaces[space.Id] = space;
        }

        foreach ((SpaceKey key, string space) in chosen)
        {
            choices[key] = space;
        }

        Minimum = int.TryParse(await settings.Get(minimumSetting, cancellation), CultureInfo.InvariantCulture, out int minimum) ? minimum : 5;
        Directory.CreateDirectory(Default.Path, own);
    }

    /// <inheritdoc />
    public Space? Find(string id)
        => id == PortalData.DefaultSpace ? Default : spaces.GetValueOrDefault(id) is { IsRemoved: false } space ? space : null;

    /// <inheritdoc />
    public bool IsReachable(Space space)
        => space.Id == PortalData.DefaultSpace ? Directory.Exists(space.Path) : Marked(space.Path) == space.Id;

    /// <inheritdoc />
    public string? Choice(SpaceKey key)
        => choices.GetValueOrDefault(key);

    /// <inheritdoc />
    public IReadOnlyList<string> ChosenItems(string app, string group)
        => [.. choices.Where(choice => choice.Key.App == app && choice.Key.Group == group && choice.Key.Item.Length > 0 && choice.Value.Length > 0).Select(choice => choice.Key.Item)];

    /// <inheritdoc />
    public Space? Of(SpaceKey key)
    {
        DataGroup group = Require(key);
        if (choices.GetValueOrDefault(key) is { Length: > 0 } own)
        {
            return Known(own);
        }

        if (key.Item.Length > 0)
        {
            return Of(key with { Item = string.Empty });
        }

        return group.IsOptional ? null : Default;
    }

    /// <inheritdoc />
    public string GroupFolder(Space space, string app, string group)
        => Path.Combine(space.Path, app, group);

    /// <inheritdoc />
    public string? Folder(SpaceKey key)
    {
        if (Of(key) is not { } space)
        {
            return null;
        }

        if (held.Any(moving => moving.App == key.App && moving.Group == key.Group && (moving.Item.Length == 0 || key.Item.Length == 0 || moving.Item == key.Item)))
        {
            throw new PortalSpaceException("Its data is being moved.");
        }

        Reach(space);
        try
        {
            string folder = Path.Combine(space.Path, key.App);
            Directory.CreateDirectory(folder, own);
            folder = Path.Combine(folder, key.Group);
            Directory.CreateDirectory(folder, own);
            if (key.Item.Length > 0)
            {
                folder = Path.Combine(folder, key.Item);
                Directory.CreateDirectory(folder, own);
            }

            return folder;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new PortalSpaceException($"The Space {space.Name} cannot be written to.");
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Items(string app, string group, CancellationToken cancellation = default)
    {
        SpaceKey whole = new(app, group);
        DataGroup declared = Require(whole);

        // An item missed because its drive is away would pass for one that is gone.
        foreach (string item in ChosenItems(app, group).Prepend(string.Empty))
        {
            if (Of(whole with { Item = item }) is { } holding)
            {
                Reach(holding);
            }
        }

        if (Of(whole) is null && ChosenItems(app, group).Count == 0)
        {
            return [];
        }

        Dictionary<string, List<Space>> found = new(StringComparer.Ordinal);
        foreach (Space space in All.Where(IsReachable))
        {
            DirectoryInfo folder = new(GroupFolder(space, app, group));
            foreach (DirectoryInfo entry in folder.Exists ? folder.EnumerateDirectories() : [])
            {
                if (!IsName(entry.Name) || entry.LinkTarget is not null)
                {
                    continue;
                }

                found.TryAdd(entry.Name, []);
                if (tree.HasFiles(entry.FullName))
                {
                    found[entry.Name].Add(space);
                }
            }
        }

        // One that is only somewhere else than it would be looked for, as after an older choice was restored.
        if (!declared.IsOptional)
        {
            foreach (string item in found.Keys.ToList())
            {
                foreach (DataGroup other in groups.Where(other => other.App == app && !other.IsOptional))
                {
                    SpaceKey key = new(app, other.Id, item);
                    if (Choice(key) is not null || Of(key) is not { } expected || !IsReachable(expected) || tree.HasFiles(Path.Combine(GroupFolder(expected, app, other.Id), item)))
                    {
                        continue;
                    }

                    List<Space> elsewhere = [.. All.Where(space => IsReachable(space) && tree.HasFiles(Path.Combine(GroupFolder(space, app, other.Id), item)))];
                    if (elsewhere is [{ } only])
                    {
                        await Choose([(key, only.Id)], cancellation: cancellation);
                    }
                }
            }
        }

        return [.. found.Keys.Order(StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public void CheckRoom(SpaceKey key, long incoming = 0)
    {
        Space space = Of(key) ?? throw new PortalSpaceException("It has no Space.");
        Reach(space);
        if (drives.Free(space.Path) - incoming < Minimum * 1024L * 1024 * 1024)
        {
            throw new PortalSpaceException($"The Space {space.Name} has less than {Minimum} GB free.");
        }
    }

    /// <inheritdoc />
    public string? Warning(SpaceKey key, SpaceKey? other = null)
    {
        if (Of(key) is not { } space)
        {
            return null;
        }

        if (!IsReachable(space))
        {
            return $"The Space {space.Name} cannot be reached.";
        }

        if (other is not null && Of(other) is { } compared && IsReachable(compared) && drives.Device(space.Path) == drives.Device(compared.Path))
        {
            return $"The Space {space.Name} is on the same drive as the data.";
        }

        return drives.Free(space.Path) < Minimum * 1024L * 1024 * 1024 ? $"The Space {space.Name} has less than {Minimum} GB free." : null;
    }

    /// <inheritdoc />
    public async Task SetMinimum(int gigabytes, CancellationToken cancellation = default)
    {
        if (gigabytes is < 0 or > 1_000_000)
        {
            throw new PortalException("Give 0 to 1000000 GB.");
        }

        await settings.Set(minimumSetting, gigabytes.ToString(CultureInfo.InvariantCulture), cancellation);
        Minimum = gigabytes;
    }

    /// <inheritdoc />
    public async Task<string?> Add(string name, string path, CancellationToken cancellation = default)
    {
        string title = name.Trim();
        if (title.Length is 0 or > 60 || title.Any(char.IsControl))
        {
            throw new PortalException("A name has up to 60 characters.");
        }

        string typed = path.Trim();
        if (!Path.IsPathFullyQualified(typed) || typed.Any(char.IsControl) || Path.TrimEndingDirectorySeparator(Path.GetFullPath(typed)) is not { Length: > 1 } folder)
        {
            throw new PortalException("Give the full path of a folder, such as /mnt/drive/portal.");
        }

        await changing.WaitAsync(cancellation);
        try
        {
            if (All.Any(space => string.Equals(space.Name, title, StringComparison.OrdinalIgnoreCase)))
            {
                throw new PortalException("Another Space has that name.");
            }

            if (File.Exists(folder))
            {
                throw new PortalException("That is a file, not a folder.");
            }

            if (access.Commands(folder) is { } commands)
            {
                return commands;
            }

            string resolved = drives.Resolve(folder);
            if (Overlaps(resolved, drives.Resolve(config.DataFolder)))
            {
                throw new PortalException("That folder is the portal's data folder, holds it or is in it.");
            }

            string? marked = Marked(folder);
            foreach (Space space in All.Where(space => space.Id != PortalData.DefaultSpace && space.Id != marked))
            {
                if (Overlaps(resolved, drives.Resolve(space.Path)))
                {
                    throw new PortalException($"That folder is the Space {space.Name}'s, holds it or is in it.");
                }
            }

            string marker = Path.Combine(folder, PortalData.Marker);
            if (marked == PortalData.DefaultSpace || (marked is null && File.Exists(marker)))
            {
                throw new PortalException($"That folder has a {PortalData.Marker} file that is not the portal's.");
            }

            // A folder that was a Space before is that Space again, so that what was given to it finds it.
            if (marked is not null && spaces.GetValueOrDefault(marked) is { IsRemoved: false } known && IsReachable(known) && drives.Resolve(known.Path) != resolved)
            {
                throw new PortalException($"That folder is a copy of the Space {known.Name}'s.");
            }

            if (marked is not null && spaces.GetValueOrDefault(marked) is { IsRemoved: false } present && IsReachable(present))
            {
                throw new PortalException($"That folder already is the Space {present.Name}.");
            }

            try
            {
                Directory.CreateDirectory(folder);
                if (marked is null)
                {
                    await using FileStream stream = new(marker, FileMode.CreateNew, FileAccess.Write);
                    marked = Secrets.New();
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(marked), cancellation);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new PortalException($"The portal cannot write to that folder: {exception.Message}");
            }

            await database.Execute(
                "INSERT INTO spaces(id, name, path, created, removed) VALUES($id, $name, $path, $now, 0) ON CONFLICT(id) DO UPDATE SET name = excluded.name, path = excluded.path, removed = 0",
                [("$id", marked), ("$name", title), ("$path", folder), ("$now", time.GetUtcNow().ToUnixTimeSeconds())],
                cancellation);
            spaces[marked] = new Space { Id = marked, Name = title, Path = folder };
            return null;
        }
        finally
        {
            changing.Release();
        }
    }

    /// <inheritdoc />
    public async Task Remove(string id, CancellationToken cancellation = default)
    {
        await changing.WaitAsync(cancellation);
        try
        {
            if (id == PortalData.DefaultSpace)
            {
                throw new PortalException("The Default Space stays.");
            }

            Space space = Find(id) ?? throw new PortalException("There is no such Space.");
            if (choices.Values.Contains(id))
            {
                throw new PortalException("Something is assigned to it.");
            }

            // One that cannot be reached is only forgotten.
            if (IsReachable(space))
            {
                List<string> own = [.. groups.Select(group => group.App).Distinct().Select(app => Path.Combine(space.Path, app)).Where(Directory.Exists)];
                if (own.Any(tree.HasFiles))
                {
                    throw new PortalException("Data is still kept in it.");
                }

                foreach (string folder in own)
                {
                    tree.RemoveEmpty(folder);
                }

                File.Delete(Path.Combine(space.Path, PortalData.Marker));
            }

            await database.Execute("UPDATE spaces SET removed = 1 WHERE id = $id", [("$id", id)], cancellation);
            spaces[id] = space with { IsRemoved = true };
        }
        finally
        {
            changing.Release();
        }
    }

    /// <inheritdoc />
    public async Task Choose(IReadOnlyList<(SpaceKey Key, string Space)> choices, IReadOnlyList<(string Sql, IReadOnlyList<(string Name, object? Value)> Parameters)>? also = null, CancellationToken cancellation = default)
    {
        await changing.WaitAsync(cancellation);
        try
        {
            foreach ((SpaceKey key, string space) in choices)
            {
                Require(key);
                if (space.Length > 0 && Find(space) is null)
                {
                    throw new PortalException("There is no such Space.");
                }
            }

            await database.Batch(
                [
                    .. choices.Select(choice => (
                        "INSERT INTO space_assignments(app_id, grp, item, space_id) VALUES($app, $group, $item, $space) ON CONFLICT(app_id, grp, item) DO UPDATE SET space_id = excluded.space_id",
                        (IReadOnlyList<(string, object?)>)[("$app", choice.Key.App), ("$group", choice.Key.Group), ("$item", choice.Key.Item), ("$space", choice.Space)])),
                    .. also ?? [],
                ],
                cancellation);
            foreach ((SpaceKey key, string space) in choices)
            {
                this.choices[key] = space;
            }
        }
        finally
        {
            changing.Release();
        }
    }

    /// <inheritdoc />
    public void Hold(IReadOnlyList<SpaceKey> keys)
        => held = keys;

    /// <inheritdoc />
    public void Release()
        => held = [];

    private DataGroup Require(SpaceKey key)
    {
        DataGroup group = groups.FirstOrDefault(group => group.App == key.App && group.Id == key.Group)
            ?? throw new ArgumentException($"'{key.App}' declares no data group '{key.Group}'.", nameof(key));
        return key.Item.Length == 0 || IsName(key.Item) ? group : throw new ArgumentException($"'{key.Item}' cannot be an item: it must be a plain folder name.", nameof(key));
    }

    private bool IsName(string item)
        => item.Length is > 0 and <= 120 && !item.StartsWith('.') && item.All(letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' or '.');

    // A choice of a Space this portal does not know, as of a backup from elsewhere: nothing is put anywhere else.
    private Space Known(string id)
        => Find(id) ?? (spaces.GetValueOrDefault(id) is { } removed ? removed : new Space { Id = id, Name = "Unknown", Path = Path.Combine("/nonexistent", id) });

    private void Reach(Space space)
    {
        if (!IsReachable(space))
        {
            throw new PortalSpaceException($"The Space {space.Name} cannot be reached.");
        }
    }

    private string? Marked(string folder)
    {
        try
        {
            string marker = Path.Combine(folder, PortalData.Marker);
            return new FileInfo(marker) is { Exists: true, Length: < 100 } && File.ReadAllText(marker).Trim() is { Length: > 0 } id && id.All(char.IsAsciiLetterOrDigit) ? id : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private bool Overlaps(string one, string other)
        => one == other || one.StartsWith($"{other}/", StringComparison.Ordinal) || other.StartsWith($"{one}/", StringComparison.Ordinal);
}
