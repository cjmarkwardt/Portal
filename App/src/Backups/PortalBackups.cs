namespace Markwardt.Portal;

/// <summary>
/// The portal's own backups, made each day once they have a Space: the database, with accounts, settings, messages and
/// avatars, and what each module keeps apart from its large data. The list of deleted accounts is kept beside them.
/// </summary>
internal interface IPortalBackups
{
    /// <summary>Lists the backups, the newest first; none while their Space cannot be reached.</summary>
    Task<IReadOnlyList<StoredBackup>> List(CancellationToken cancellation = default);

    /// <summary>Gets when the last one was made.</summary>
    Task<DateTimeOffset?> Made(CancellationToken cancellation = default);

    /// <summary>Gets what is wrong with the backups, to warn admins of, or <see langword="null" />.</summary>
    Task<string?> Problem(CancellationToken cancellation = default);

    /// <summary>Gets why backups are not being made, or a restore did not finish, or <see langword="null" />.</summary>
    Task<string?> Failure(CancellationToken cancellation = default);

    /// <summary>Makes a backup now, and returns why it failed, if it did.</summary>
    Task<string?> Make(CancellationToken cancellation = default);

    /// <summary>Makes one when the last is a day old and nothing else is under way.</summary>
    Task MakeDue(CancellationToken cancellation = default);

    /// <summary>
    /// Puts back the portal and its modules as they were in a backup, and deletes again what was deleted since. The
    /// state as it is gets backed up first. The portal has to be restarted afterwards.
    /// </summary>
    /// <returns>The modules whose part could not be restored.</returns>
    /// <exception cref="PortalException">Nothing was restored.</exception>
    Task<IReadOnlyList<string>> Restore(string name, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class PortalBackups(
    ISpaces spaces,
    IDatabase database,
    ISettingsStore settings,
    IModuleCatalog catalog,
    IModuleHost modules,
    IDeletionList deletions,
    IAccountDeletion deletion,
    IMaintenance maintenance,
    IStorageGate gate,
    IDrives drives,
    IFileTree tree,
    PortalInstallation installation,
    TimeProvider time,
    ILogger<PortalBackups> logger) : IPortalBackups
{
    private readonly SpaceKey key = new(PortalData.App, PortalData.Backups);
    private readonly int daily = 7;
    private readonly int beforeRestores = 3;
    private readonly TimeSpan between = TimeSpan.FromHours(23.5);
    private readonly string manifestName = "backup.json";
    private readonly string databaseName = "portal.db";
    private readonly string partial = ".partial";
    private readonly string madeSetting = "backup.made";
    private readonly string errorSetting = "backup.error";
    private readonly string noteSetting = "backup.note";
    private readonly string pendingSetting = "restore.pending";
    private readonly Regex stamp = new(@"^[0-9]{8}-[0-9]{6}-[0-9]{3}\z");
    private readonly UnixFileMode own = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredBackup>> List(CancellationToken cancellation = default)
    {
        if (Folder() is not { } folder)
        {
            return [];
        }

        List<StoredBackup> found = [];
        foreach (string path in Directory.EnumerateDirectories(folder))
        {
            string name = Path.GetFileName(path);
            if (stamp.IsMatch(name) && await Manifest(path, cancellation) is { } manifest)
            {
                found.Add(new StoredBackup(name, manifest));
            }
        }

        return [.. found.OrderByDescending(backup => backup.Name, StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public async Task<DateTimeOffset?> Made(CancellationToken cancellation = default)
        => long.TryParse(await settings.Get(madeSetting, cancellation), CultureInfo.InvariantCulture, out long seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    /// <inheritdoc />
    public async Task<string?> Failure(CancellationToken cancellation = default)
    {
        if (await settings.Get(pendingSetting, cancellation) is { } pending)
        {
            return $"Restoring the backup {pending} did not finish. Restore again.";
        }

        return spaces.Of(key) is not null && await settings.Get(errorSetting, cancellation) is { } error ? $"Backups are failing: {error}" : null;
    }

    /// <inheritdoc />
    public async Task<string?> Problem(CancellationToken cancellation = default)
    {
        if (await Failure(cancellation) is { } failure)
        {
            return failure;
        }

        if (spaces.Of(key) is not { } space)
        {
            return null;
        }

        if (spaces.Warning(key) is { } warning)
        {
            return warning;
        }

        // The data is in the data folder and in whatever Spaces were given to it.
        IEnumerable<string> data = spaces.Groups
            .Where(group => group.App != PortalData.App || group.Id != PortalData.Backups)
            .Select(group => spaces.Of(new SpaceKey(group.App, group.Id)))
            .Where(other => other is not null && spaces.IsReachable(other))
            .Select(other => other!.Path)
            .Prepend(spaces.Find(PortalData.DefaultSpace)!.Path);
        string device = drives.Device(space.Path);
        return data.Any(path => drives.Device(path) == device) ? "Portal backups are on the same drive as the data." : await settings.Get(noteSetting, cancellation);
    }

    /// <inheritdoc />
    public async Task<string?> Make(CancellationToken cancellation = default)
    {
        using IDisposable turn = gate.TryEnter("backing up") ?? throw new PortalException($"The portal is busy {gate.Busy}. Try again in a moment.");
        return await Write(false, null, cancellation);
    }

    /// <inheritdoc />
    public async Task MakeDue(CancellationToken cancellation = default)
    {
        if (spaces.Of(key) is null || (await Made(cancellation) is { } made && time.GetUtcNow() - made < between))
        {
            return;
        }

        using IDisposable? turn = gate.TryEnter("backing up");
        if (turn is not null)
        {
            await Write(false, null, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Restore(string name, CancellationToken cancellation = default)
    {
        if (!maintenance.IsOn)
        {
            throw new PortalException("Turn on maintenance mode to restore a backup.");
        }

        using IDisposable turn = gate.TryEnter("restoring a backup") ?? throw new PortalException($"The portal is busy {gate.Busy}. Try again in a moment.");
        string folder = Folder() ?? throw new PortalException("The Space of the portal backups cannot be reached.");
        string source = Path.Combine(folder, name);
        if (!stamp.IsMatch(name) || await Manifest(source, cancellation) is not { } manifest || !File.Exists(Path.Combine(source, databaseName)))
        {
            throw new PortalException("There is no such backup.");
        }

        await database.Check(Path.Combine(source, databaseName), cancellation);
        List<BuiltInModule> parts = [.. manifest.Modules.Select(catalog.Find).OfType<BuiltInModule>()];
        if (parts.FirstOrDefault(module => !modules.IsRunning(module.Id)) is { } missing)
        {
            throw new PortalException($"Enable {missing.Manifest.Name} first: it restores its own part.");
        }

        if (await Write(true, name, cancellation) is { } error)
        {
            throw new PortalException($"Nothing was restored, since what is there now could not be backed up first: {error}");
        }

        // From here on it runs to its end, whatever becomes of the request.
        await settings.Set(pendingSetting, name, CancellationToken.None);
        IReadOnlyList<DeletionRecord> deleted = await deletions.Read(folder, CancellationToken.None);
        try
        {
            await database.Restore(Path.Combine(source, databaseName), CancellationToken.None);
        }
        catch (SqliteException exception)
        {
            // All or none of it is taken back, so the portal is as it was.
            await settings.Set(pendingSetting, null, CancellationToken.None);
            throw new PortalException($"Nothing was restored: {exception.Message}");
        }

        await spaces.Load(CancellationToken.None);
        await deletions.Merge(deleted, CancellationToken.None);
        List<string> failed = [];
        foreach (BuiltInModule module in parts)
        {
            string part = Path.Combine(source, "modules", module.Id);
            if (!await modules.Ask(module.Id, "Restoring a backup", hooks => hooks.Restore(part)))
            {
                failed.Add(module.Manifest.Name);
            }
        }

        await deletion.Replay(CancellationToken.None);
        if (failed.Count == 0)
        {
            await settings.Set(pendingSetting, null, CancellationToken.None);
        }

        logger.LogInformation("The backup {Name} was restored.", name);
        return failed;
    }

    private async Task<string?> Write(bool beforeRestore, string? keep, CancellationToken cancellation)
    {
        if (spaces.Of(key) is null)
        {
            // Restoring needs a backup to read, so there is a Space then.
            return "Give Portal Backups a Space first.";
        }

        string? started = null;
        try
        {
            string folder = spaces.Folder(key)!;
            spaces.CheckRoom(key);
            IReadOnlyList<StoredBackup> before = await List(cancellation);
            DateTimeOffset now = time.GetUtcNow();
            string name = now.UtcDateTime.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string target = Path.Combine(folder, name);
            while (Directory.Exists(target))
            {
                now = now.AddMilliseconds(1);
                name = now.UtcDateTime.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                target = Path.Combine(folder, name);
            }

            started = target + partial;
            Directory.CreateDirectory(started, own);
            await database.Copy(Path.Combine(started, databaseName), cancellation);
            List<string> parts = [];
            List<string> notes = [];
            foreach (BuiltInModule module in catalog.Modules)
            {
                string part = Path.Combine(started, "modules", module.Id);
                Directory.CreateDirectory(part, own);
                if (modules.IsRunning(module.Id))
                {
                    if (!await modules.Ask(module.Id, "Backing up", hooks => hooks.Backup(part, cancellation)))
                    {
                        throw new IOException($"{module.Manifest.Name} could not back up what it keeps; its log says why.");
                    }

                    parts.Add(module.Id);
                }
                else if (before.FirstOrDefault(backup => backup.Manifest.Modules.Contains(module.Id)) is { } earlier)
                {
                    // One that is off keeps its data as it was, which an earlier backup holds.
                    await tree.Copy([.. Directory.EnumerateFileSystemEntries(Path.Combine(folder, earlier.Name, "modules", module.Id))], part, cancellation);
                    parts.Add(module.Id);
                }
                else
                {
                    notes.Add($"{module.Manifest.Name} is not running, so this backup has nothing of it.");
                }
            }

            BackupManifest manifest = new() { Time = now, Version = installation.Version, IsBeforeRestore = beforeRestore, Modules = parts };
            await File.WriteAllTextAsync(Path.Combine(started, manifestName), JsonSerializer.Serialize(manifest), cancellation);
            Shut(new DirectoryInfo(started));
            if ((File.GetUnixFileMode(started) & ~own) != 0)
            {
                throw new IOException("The drive cannot keep files private, which backups need.");
            }

            Directory.Move(started, target);
            started = null;
            await deletions.KeepCopy(folder, cancellation);
            if (!beforeRestore)
            {
                await settings.Set(madeSetting, now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), cancellation);
            }

            await settings.Set(errorSetting, null, cancellation);
            await settings.Set(noteSetting, notes.Count == 0 ? null : string.Join(" ", notes), cancellation);
            await Rotate(folder, keep, cancellation);
            return null;
        }
        catch (Exception exception) when (exception is PortalSpaceException or PortalException or IOException or UnauthorizedAccessException or SqliteException)
        {
            logger.LogWarning(exception, "Backing up the portal failed.");
            try
            {
                if (started is not null && Directory.Exists(started))
                {
                    tree.Delete(started);
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                logger.LogDebug(failure, "The unfinished backup stays.");
            }

            await settings.Set(errorSetting, exception.Message, CancellationToken.None);
            return exception.Message;
        }
    }

    // Keeps the last daily ones and the last made before restores; only folders the portal named are touched.
    private async Task Rotate(string folder, string? keep, CancellationToken cancellation)
    {
        IReadOnlyList<StoredBackup> all = await List(cancellation);
        foreach (StoredBackup old in all.Where(backup => !backup.Manifest.IsBeforeRestore).Skip(daily)
            .Concat(all.Where(backup => backup.Manifest.IsBeforeRestore).Skip(beforeRestores))
            .Where(backup => backup.Name != keep))
        {
            tree.Delete(Path.Combine(folder, old.Name));
        }

        foreach (string path in Directory.EnumerateDirectories(folder).Where(path => path.EndsWith(partial, StringComparison.Ordinal) && stamp.IsMatch(Path.GetFileNameWithoutExtension(path))).ToList())
        {
            tree.Delete(path);
        }
    }

    private async Task<BackupManifest?> Manifest(string backup, CancellationToken cancellation)
    {
        string path = Path.Combine(backup, manifestName);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<BackupManifest>(await File.ReadAllTextAsync(path, cancellation)) : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string? Folder()
    {
        try
        {
            return spaces.Folder(key);
        }
        catch (PortalSpaceException)
        {
            return null;
        }
    }

    // A backup holds password hashes and the mail password: it is the portal account's alone.
    private void Shut(FileSystemInfo entry)
    {
        if (entry.LinkTarget is not null)
        {
            return;
        }

        if (entry is DirectoryInfo folder)
        {
            File.SetUnixFileMode(folder.FullName, own);
            foreach (FileSystemInfo child in folder.EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false }))
            {
                Shut(child);
            }
        }
        else
        {
            File.SetUnixFileMode(entry.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
}
