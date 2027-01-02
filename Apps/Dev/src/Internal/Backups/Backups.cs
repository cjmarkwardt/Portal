namespace Markwardt.Portal.Dev;

/// <summary>Backups of suites, which portal admins manage, in the Space the portal gives them.</summary>
internal interface IBackups
{
    /// <summary>All suites' backups, and those of deleted ones.</summary>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>What there is.</returns>
    Task<BackupsView> View(CancellationToken cancellation = default);

    /// <summary>What a suite's owners are warned about its backups.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The warning, or null.</returns>
    Task<string?> Warning(string suiteId, CancellationToken cancellation = default);

    /// <summary>Sets the time between backups.</summary>
    /// <param name="hours">The hours.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    /// <exception cref="DevException">The time is out of range.</exception>
    Task SetHours(int hours, CancellationToken cancellation = default);

    /// <summary>Leaves a suite out of backups, or puts it back in.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="isLeftOut">Whether it is left out.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task SetLeftOut(string suiteId, bool isLeftOut, CancellationToken cancellation = default);

    /// <summary>Backs a suite up, noting how it went.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>What it failed with, or null.</returns>
    Task<string?> Make(string suiteId, CancellationToken cancellation = default);

    /// <summary>Backs up every suite that is due.</summary>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task MakeDue(CancellationToken cancellation = default);

    /// <summary>Puts a suite back as a backup had it, one that was deleted or lost too.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="backup">The backup.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Restore(string suiteId, string backup, CancellationToken cancellation = default);

    /// <summary>Notes that a suite was deleted, so that its backups are only kept a while longer.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="name">Its name.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Forget(string suiteId, string name, CancellationToken cancellation = default);

    /// <summary>Removes the backups of suites deleted long enough ago.</summary>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Expire(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="portal">The portal, for its Spaces.</param>
/// <param name="store">The state.</param>
/// <param name="database">The databases.</param>
/// <param name="worker">The worker.</param>
/// <param name="folders">The suite folders.</param>
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="releases">The releases.</param>
/// <param name="deployments">Deploys releases.</param>
/// <param name="actions">The actions.</param>
/// <param name="removal">Deletes again what deleted accounts had.</param>
/// <param name="maintenance">Says when nothing is written.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
internal sealed class Backups([FromKeyedServices(DevModule.Key)] IPortal portal, IStore store, IDatabase database, IWorkerClient worker, ISuiteFolders folders, IAccess access, IPeople people, INotifier notifier, IReleases releases, IDeployments deployments, IActions actions, IAccountRemoval removal, IMaintenance maintenance, TimeProvider time, ILogger<Backups> logger) : IBackups
{
    private readonly SemaphoreSlim one = new(1, 1);
    private readonly int kept = 7;
    private readonly int daily = 24;
    private readonly TimeSpan keptAfterDeletion = TimeSpan.FromDays(90);
    private readonly string marker = "deleted.json";
    private readonly Regex stamp = new(@"^[0-9]{8}-[0-9]{6}-[0-9]{3}\z");

    private sealed record Named(string Suite, Dictionary<string, (string UrlId, int NextNumber)> Products);

    private sealed record Kept(Dictionary<string, string> Secrets);

    /// <inheritdoc />
    public async Task<BackupsView> View(CancellationToken cancellation = default)
    {
        (int hours, List<SuiteBackups> suites, List<DeletedSuiteData> deleted) = await store.Run(
            () => (
                Hours,
                store.Global.Suites.Where(entry => !entry.IsOld)
                    .Select(entry => new SuiteBackups { Id = entry.Id, Name = entry.Name, IsLeftOut = entry.IsLeftOut, LastBackup = entry.LastBackup, Error = entry.BackupError })
                    .OrderBy(suite => suite.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                store.Global.DeletedSuites.Where(record => store.Global.Suites.Find(record.Id) is null).OrderByDescending(record => record.Time).ToList()),
            cancellation);
        bool isAvailable = await IsAvailable(cancellation);
        HashSet<string> held = [.. await Items(DataGroups.Backups, cancellation) ?? []];
        List<SuiteBackups> shown = [];
        foreach (SuiteBackups suite in suites)
        {
            shown.Add(suite with
            {
                Backups = held.Contains(suite.Id) ? List(await folders.Find(DataGroups.Backups, suite.Id, cancellation)) : [],
                Warning = isAvailable ? await SharedDrive(suite.Id, cancellation) : null,
            });
        }

        List<DeletedBackups> gone = [];
        foreach (DeletedSuiteData record in deleted.Where(record => held.Contains(record.Id)))
        {
            IReadOnlyList<string> backups = List(await folders.Find(DataGroups.Backups, record.Id, cancellation));
            if (backups.Count > 0)
            {
                gone.Add(new() { Id = record.Id, Name = record.Name, Until = record.Time + keptAfterDeletion, Backups = backups });
            }
        }

        return new() { IsAvailable = isAvailable, Hours = hours, Suites = shown, Deleted = gone };
    }

    /// <inheritdoc />
    public async Task<string?> Warning(string suiteId, CancellationToken cancellation = default)
    {
        string? error = await store.Run(() => store.Global.Suites.Find(suiteId)?.BackupError, cancellation);
        if (error is not null)
        {
            return $"Backups are failing: {error}";
        }

        return await IsAvailable(cancellation) ? await SharedDrive(suiteId, cancellation) : null;
    }

    /// <inheritdoc />
    public Task SetHours(int hours, CancellationToken cancellation = default)
        => hours is < 1 or > 24 * 30
            ? throw new DevException("Give 1 to 720 hours.")
            : store.Run(() => store.Global.Meta.BackupHours = hours, cancellation);

    /// <inheritdoc />
    public Task SetLeftOut(string suiteId, bool isLeftOut, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                SuiteEntry entry = store.Global.Suites.Find(suiteId) ?? throw DevException.Missing("The suite");
                entry.IsLeftOut = isLeftOut;
                if (isLeftOut)
                {
                    entry.BackupError = null;
                }
            },
            cancellation);

    /// <inheritdoc />
    public async Task<string?> Make(string suiteId, CancellationToken cancellation = default)
    {
        await one.WaitAsync(cancellation);
        try
        {
            RequireRunning();
            if (!await IsAvailable(cancellation))
            {
                return "Give Suite Backups a Space in the portal's Storage first.";
            }

            (SuiteRef Reference, string? Releases, string? Attachments)? target = await store.Run(
                () =>
                {
                    if (store.Suite(suiteId) is not { } suite || store.Global.Suites.Find(suiteId) is not { } entry)
                    {
                        return ((SuiteRef, string?, string?)?)null;
                    }

                    entry.LastBackupTry = time.GetUtcNow();
                    return (suite.Ref, suite.ReleaseRoot, suite.AttachmentRoot);
                },
                cancellation);
            if (target is not var (reference, releaseFiles, attached))
            {
                return "The suite cannot be reached.";
            }

            string? error = null;
            try
            {
                if (releaseFiles is null || attached is null)
                {
                    throw new DevException("Its release files or attachments cannot be reached.");
                }

                string root = await portal.Spaces.Folder(DataGroups.Backups, suiteId, cancellation)
                    ?? throw new DevException("Suite Backups have no Space.");
                string folder = Path.Combine(root, time.GetUtcNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture));
                await Write(suiteId, reference, releaseFiles, attached, root, folder, cancellation);
            }
            catch (Exception exception) when (exception is PortalSpaceException or DevException or IOException or UnauthorizedAccessException or SqliteException)
            {
                // What it has stays for the next one to go on from, and is no backup until its records are in place.
                logger.LogWarning(exception, "Backing up the suite {Suite} failed.", suiteId);
                error = exception.Message;
            }

            await Note(suiteId, error, cancellation);
            return error;
        }
        finally
        {
            one.Release();
        }
    }

    /// <inheritdoc />
    public async Task MakeDue(CancellationToken cancellation = default)
    {
        if (maintenance.IsOn || !await IsAvailable(cancellation))
        {
            return;
        }

        List<string> due = await store.Run(
            () => store.Global.Suites
                .Where(entry => !entry.IsOld && !entry.IsLeftOut && store.Suite(entry.Id) is not null
                    && ((entry.LastBackupTry ?? entry.LastBackup) is not { } last || last.AddHours(Hours) <= time.GetUtcNow()))
                .Select(entry => entry.Id)
                .ToList(),
            cancellation);
        foreach (string suiteId in due.TakeWhile(_ => !maintenance.IsOn))
        {
            await Make(suiteId, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Restore(string suiteId, string backup, CancellationToken cancellation = default)
    {
        await one.WaitAsync(cancellation);
        try
        {
            RequireRunning();
            string? root = (await Items(DataGroups.Backups, cancellation))?.Contains(suiteId) == true
                ? await folders.Find(DataGroups.Backups, suiteId, cancellation)
                : null;
            if (root is null || !List(root).Contains(backup))
            {
                throw DevException.Missing("The backup");
            }

            string source = Path.Combine(root, backup);
            if (await store.Run(() => store.Suite(suiteId) is not null, cancellation))
            {
                await RestoreHere(suiteId, source, cancellation);
            }
            else
            {
                await Recreate(suiteId, source, cancellation);
            }

            TryDelete(Path.Combine(root, marker));
        }
        finally
        {
            one.Release();
        }

        // The backup may hold what an account deleted since it was made had written.
        await removal.Reapply(cancellation);
    }

    /// <inheritdoc />
    public async Task Forget(string suiteId, string name, CancellationToken cancellation = default)
    {
        DeletedSuiteData record = new() { Id = suiteId, Name = name, Time = time.GetUtcNow() };
        await store.Run(
            () =>
            {
                store.Global.DeletedSuites.Remove(suiteId);
                store.Global.DeletedSuites.Add(record);
            },
            cancellation);
        if ((await Items(DataGroups.Backups, cancellation))?.Contains(suiteId) == true
            && await folders.Find(DataGroups.Backups, suiteId, cancellation) is { } root && List(root).Count > 0)
        {
            try
            {
                // Beside the backups too, for a list of suites restored from before the deletion.
                await File.WriteAllTextAsync(Path.Combine(root, marker), JsonSerializer.Serialize(record), cancellation);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(exception, "The deletion of the suite {Suite} could not be noted beside its backups.", suiteId);
            }
        }
    }

    /// <inheritdoc />
    public async Task Expire(CancellationToken cancellation = default)
    {
        if (maintenance.IsOn)
        {
            return;
        }

        await one.WaitAsync(cancellation);
        try
        {
            IReadOnlyList<string>? held = await Items(DataGroups.Backups, cancellation);
            IReadOnlyList<string>? suites = await Items(DataGroups.Repositories, cancellation);

            await removal.Note(cancellation);

            // Without both, nothing can be told apart from a drive that is away.
            if (held is null || suites is null || !await IsAvailable(cancellation))
            {
                return;
            }

            foreach (string suiteId in held)
            {
                if (await folders.Find(DataGroups.Backups, suiteId, cancellation) is not { } root)
                {
                    continue;
                }

                if (ReadMarker(Path.Combine(root, marker)) is { } noted)
                {
                    if (suites.Contains(suiteId) && await folders.Find(DataGroups.Repositories, suiteId, cancellation) is { } here && File.Exists(Path.Combine(here, "suite.db")))
                    {
                        TryDelete(Path.Combine(root, marker));
                        continue;
                    }

                    await store.Run(
                        () =>
                        {
                            if (store.Global.Suites.Find(suiteId) is { IsOld: false } && store.Suite(suiteId) is null)
                            {
                                store.Remove(suiteId);
                            }

                            if (store.Global.DeletedSuites.Find(suiteId) is null && store.Global.Suites.Find(suiteId) is null)
                            {
                                store.Global.DeletedSuites.Add(new() { Id = suiteId, Name = noted.Name, Time = noted.Time });
                            }
                        },
                        cancellation);
                }

                DateTimeOffset? deleted = await store.Run(() => store.Global.Suites.Find(suiteId) is null ? store.Global.DeletedSuites.Find(suiteId)?.Time : null, cancellation);
                if (deleted + keptAfterDeletion <= time.GetUtcNow())
                {
                    Remove(root);
                }
            }

            await store.Run(
                () =>
                {
                    foreach (DeletedSuiteData record in store.Global.DeletedSuites.Where(record => record.Time + keptAfterDeletion <= time.GetUtcNow()).ToList())
                    {
                        store.Global.DeletedSuites.Remove(record.Id);
                    }
                },
                cancellation);
        }
        finally
        {
            one.Release();
        }
    }

    private int Hours => store.Global.Meta.BackupHours is > 0 and int set ? set : daily;

    private async Task<bool> IsAvailable(CancellationToken cancellation = default)
    {
        try
        {
            return await portal.Spaces.Folder(DataGroups.Backups, cancellation: cancellation) is not null;
        }
        catch (PortalSpaceException)
        {
            // It has a Space, which is away.
            return true;
        }
    }

    private async Task<IReadOnlyList<string>?> Items(string group, CancellationToken cancellation = default)
    {
        try
        {
            return await portal.Spaces.Items(group, cancellation);
        }
        catch (Exception exception) when (exception is PortalSpaceException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<string?> SharedDrive(string suiteId, CancellationToken cancellation = default)
    {
        try
        {
            return await portal.Spaces.Warning(DataGroups.Backups, DataGroups.Repositories, suiteId, cancellation);
        }
        catch (PortalSpaceException exception)
        {
            return exception.Message;
        }
    }

    // Only folders named as backups are, with their records, which are written last.
    private IReadOnlyList<string> List(string? root)
    {
        try
        {
            return root is not null && Directory.Exists(root)
                ? [.. Directory.EnumerateDirectories(root).Select(path => Path.GetFileName(path)).Where(name => stamp.IsMatch(name) && File.Exists(Path.Combine(root, name, "suite.db"))).Order(StringComparer.Ordinal).Reverse()]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private async Task Write(string suiteId, SuiteRef reference, string releaseFiles, string attached, string root, string folder, CancellationToken cancellation = default)
    {
        // What did not change since the newest earlier backup is shared with it, and one that was cut off is gone on from.
        string? previous = List(root).Select(name => Path.Combine(root, name)).FirstOrDefault(other => other != folder);
        string? begun = Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).Where(path => path != folder && stamp.IsMatch(Path.GetFileName(path)) && !File.Exists(Path.Combine(path, "suite.db"))).Max(StringComparer.Ordinal)
            : null;
        if (begun is not null && !Directory.Exists(folder))
        {
            Directory.Move(begun, folder);
        }

        // Only Dev's own account reads it: it holds everything of the suite.
        Directory.CreateDirectory(folder);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        // The records are read first, so that all they name is copied after, and put in place last: a folder with them is
        // a whole backup. What they name may only be missing when it was deleted meanwhile, and then they are read again.
        string records = Path.Combine(folder, "records");
        IReadOnlyList<string> named;
        do
        {
            named = await Holdings(suiteId, cancellation);
            Paths.Delete(records);
            Directory.CreateDirectory(records);
            await database.Copy(Path.Combine(reference.Location, "suite.db"), Path.Combine(records, "suite.db"), cancellation);
            await Scrub(suiteId, records, cancellation);
            await worker.Send(new BackUpSuite { Suite = reference, Destination = folder, Previous = previous }, cancellation);
            foreach ((string name, string source) in Copied(reference.Location, releaseFiles, attached))
            {
                Paths.Copy(source, Path.Combine(folder, name), previous is null ? null : Path.Combine(previous, name), cancellation);
            }
        }
        while (named.Except(await Holdings(suiteId, cancellation)).Any());

        File.Move(Path.Combine(records, "suite.db"), Path.Combine(folder, "suite.db"));
        Paths.Delete(records);

        HashSet<string> keep = [.. List(root).Take(kept)];
        foreach (string old in Directory.EnumerateDirectories(root).Where(path => stamp.IsMatch(Path.GetFileName(path)) && !keep.Contains(Path.GetFileName(path))).ToList())
        {
            Paths.Delete(old);
        }
    }

    // What of the suite has files that go when it is deleted.
    private Task<IReadOnlyList<string>> Holdings(string suiteId, CancellationToken cancellation = default)
        => store.Run<IReadOnlyList<string>>(
            () => store.Suite(suiteId) is { } suite ? [.. suite.Products.Select(product => product.Id), .. suite.Releases.Select(release => release.Id)] : throw new DevException("The suite cannot be reached."),
            cancellation);

    private (string Name, string Folder)[] Copied(string location, string releaseFiles, string attached)
        => [("releases", releaseFiles), ("attachments", attached), ("runs", Path.Combine(location, "runs"))];

    private Task Note(string suiteId, string? error, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                if (store.Global.Suites.Find(suiteId) is not { } entry)
                {
                    return;
                }

                if (error is not null && entry.BackupError is null && store.Suite(suiteId) is { } suite)
                {
                    IReadOnlyList<string> owners = access.Actual<IReadOnlyList<string>>(() => [.. suite.Data.Members.Keys.Where(id => access.IsOwner(suite.Data, id))]);
                    notifier.Tell(
                        suite,
                        new() { Kind = NoticeKinds.Backups, Thing = $"backup:{suiteId}", Title = suite.Data.Name, Text = $"The backup failed. {error}", Path = $"_/suites/{suite.Id}" },
                        owners.Union(people.All.Where(user => user.IsAdmin).Select(user => user.Id)));
                }
                else if (error is null && entry.BackupError is not null)
                {
                    notifier.Withdraw($"backup:{suiteId}");
                }

                entry.BackupError = error;
                entry.LastBackup = error is null ? time.GetUtcNow() : entry.LastBackup;
            },
            cancellation);

    private async Task RestoreHere(string suiteId, string source, CancellationToken cancellation = default)
    {
        (SuiteRef reference, string releaseFiles, string attached, Named named, Kept secrets) = await store.Run(
            () =>
            {
                SuiteState suite = store.Suite(suiteId) ?? throw DevException.Missing("The suite");
                if (suite.Jobs.Count > 0 || suite.Imports.Any(import => import.Problem is null) || suite.Releases.Any(releases.IsUnderway))
                {
                    throw new DevException("Wait until no work runs in the suite.");
                }

                return (suite.Ref, suite.ReleaseFolder, suite.AttachmentFolder,
                    new Named(suite.Data.UrlId, suite.Products.ToDictionary(product => product.Id, product => (product.UrlId, product.NextNumber))),
                    new Kept(suite.Products.SelectMany(product => product.Secrets).ToDictionary(secret => secret.Id, secret => secret.Value)));
            },
            cancellation);
        await worker.Send(new RestoreSuiteData { Suite = reference, Source = source }, cancellation);
        Bring(source, reference.Location, releaseFiles, attached);
        await store.Reload(suiteId, cancellation);
        await store.Run(
            () =>
            {
                SuiteState suite = store.Suite(suiteId)!;
                Settle(suite);
                Keep(suite, named);
                Keep(suite, secrets);
            },
            cancellation);
    }

    // A suite that is no longer here, deleted or lost with its drive.
    private async Task Recreate(string suiteId, string source, CancellationToken cancellation = default)
    {
        if (await store.Run(() => store.Global.Suites.Find(suiteId) is { IsOld: true }, cancellation))
        {
            throw new DevException("That suite is from before an upgrade, and is not restored.");
        }

        await folders.CheckRoom(DataGroups.Repositories, suiteId, cancellation);
        SuiteState read = new(suiteId, "");
        if (!await folders.Resolve(read, cancellation) || read.ReleaseRoot is null || read.AttachmentRoot is null)
        {
            throw new DevException("Where the suite was stored cannot be reached.");
        }

        // Read now, as the URL ID may be taken and replaced as soon as the records are back.
        SuiteState kept = new(suiteId, source);
        await database.Load(kept.File, kept.All, cancellation);
        await worker.Send(new RestoreSuiteData { Suite = read.Ref, Source = source }, cancellation);
        Bring(source, read.Location, read.ReleaseRoot, read.AttachmentRoot);
        await store.Run(
            () =>
            {
                if (store.Global.Suites.Find(suiteId) is null)
                {
                    store.Global.Suites.Add(new() { Id = suiteId });
                }

                store.Global.DeletedSuites.Remove(suiteId);
            },
            cancellation);
        await store.Reload(suiteId, cancellation);
        await store.Run(
            () =>
            {
                SuiteState suite = store.Suite(suiteId) ?? throw DevException.Missing("The suite");
                Settle(suite);
                suite.Data.Invites.Clear();
            },
            cancellation);
    }

    // Keys and secrets are not in a backup, so that whoever gets hold of one cannot use them.
    private async Task Scrub(string suiteId, string folder, CancellationToken cancellation = default)
    {
        SuiteState copy = new(suiteId, folder);
        await database.Load(copy.File, copy.All, cancellation);
        foreach (ProductData product in copy.Products)
        {
            foreach (SecretData secret in product.Secrets)
            {
                secret.Value = "";
            }
        }

        List<DocumentWrite> writes = [.. copy.All.SelectMany(documents => documents.Changes())];
        if (writes.Count > 0)
        {
            await database.Save(copy.File, writes);
        }

        await database.Compact(copy.File, cancellation);
    }

    // What a suite still has when it is restored in place is not asked for again.
    private void Keep(SuiteState suite, Kept secrets)
    {
        foreach (SecretData secret in suite.Products.SelectMany(product => product.Secrets).Where(secret => secret.Value.Length == 0))
        {
            secret.Value = secrets.Secrets.GetValueOrDefault(secret.Id, "");
        }
    }

    // Addresses are of now, not of when the backup was made, and a number once given is not given again.
    private void Keep(SuiteState suite, Named named)
    {
        suite.Data.UrlId = named.Suite;
        HashSet<string> used = [.. named.Products.Values.Select(product => product.UrlId)];
        foreach (ProductData product in suite.Products)
        {
            if (named.Products.TryGetValue(product.Id, out (string UrlId, int NextNumber) before))
            {
                product.UrlId = before.UrlId;
                product.NextNumber = Math.Max(product.NextNumber, before.NextNumber);
            }
            else if (used.Contains(product.UrlId))
            {
                product.UrlId = Ids.New();
            }
        }
    }

    private void Bring(string backup, string location, string releaseFiles, string attached)
    {
        foreach ((string name, string target) in Copied(location, releaseFiles, attached))
        {
            Paths.Copy(Path.Combine(backup, name), target);
        }

        // In one step, as the suite is loaded once its records are there.
        string records = Path.Combine(location, "suite.db");
        File.Copy(Path.Combine(backup, "suite.db"), records + ".partial", true);
        File.Move(records + ".partial", records, true);
    }

    // What was under way when the backup was made is no longer.
    private void Settle(SuiteState suite)
    {
        foreach (JobData job in suite.Jobs.ToList())
        {
            // An update landed in the files or did not, and leaves nothing to resume either way.
            if (job.Kind == JobKind.Update && suite.Changes.Find(job.ChangeId) is { } updating)
            {
                updating.State = job.Before ?? ChangeState.Ready;
            }

            suite.Jobs.Remove(job.Id);
        }

        // What was being imported was not in the backup, and nobody is fetching it now.
        foreach (ImportData import in suite.Imports.Where(import => import.Problem is null))
        {
            import.Problem = "It was not finished when the backup was made.";
        }

        foreach (ChangeData change in suite.Changes)
        {
            change.JobId = null;
            change.NeedsTitle = change.NeedsTitle || change.TitleJobId is not null;
            change.TitleJobId = null;

            // What a runner had sent and was not yet taken in is not in a backup.
            change.Unapplied = null;
            if (change.State == ChangeState.Working)
            {
                change.State = ChangeState.Paused;
                change.Interrupted = true;
                change.Pause = new() { Reason = "Restored from a backup" };
            }
        }

        // Its changes that were being worked on are paused, and it would start others in their place.
        foreach (CycleData cycle in suite.Products.Where(product => product.Cycles.Count > 0).SelectMany(product => product.Cycles).Where(cycle => !cycle.IsPaused))
        {
            cycle.IsPaused = true;
            cycle.PauseReason = "Restored from a backup";
        }

        foreach (ReleaseData release in suite.Releases.Where(release => releases.IsUnderway(release) || deployments.IsDeploying(release)).ToList())
        {
            releases.Fail(suite, release, "Restored from a backup.");
        }

        foreach (RunData run in suite.Runs.Where(run => run.State is RunState.Waiting or RunState.Running).ToList())
        {
            actions.Finish(suite, run, false, "Restored from a backup.");
        }
    }

    private void RequireRunning()
    {
        if (maintenance.IsOn)
        {
            throw new DevException("The portal is in maintenance.", 503);
        }
    }

    private DeletedSuiteData? ReadMarker(string file)
    {
        try
        {
            return File.Exists(file) ? JsonSerializer.Deserialize<DeletedSuiteData>(File.ReadAllText(file)) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    // Only what Dev wrote there: the backups, named by their times, and its own notes.
    private void Remove(string root)
    {
        try
        {
            foreach (string backup in Directory.EnumerateDirectories(root).Where(path => stamp.IsMatch(Path.GetFileName(path))).ToList())
            {
                Paths.Delete(backup);
            }

            File.Delete(Path.Combine(root, marker));
            if (!Directory.EnumerateFileSystemEntries(root).Any())
            {
                Directory.Delete(root);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Old backups could not be removed.");
        }
    }

    private void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(exception, "A note stays.");
        }
    }
}
