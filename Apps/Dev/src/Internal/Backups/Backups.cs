namespace Markwardt.Portal.Dev;

/// <summary>Backups of suites.</summary>
internal interface IBackups
{
    /// <summary>The backups of a suite, newest first.</summary>
    /// <param name="backupLocation">Where backups go.</param>
    /// <param name="suiteId">The suite.</param>
    /// <returns>The result.</returns>
    IReadOnlyList<string> List(string backupLocation, string suiteId);

    /// <summary>Backs a suite up, noting how it went.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Make(string suiteId, CancellationToken cancellation = default);

    /// <summary>Puts a suite back as a backup had it.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="backup">The backup.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Restore(string suiteId, string backup, CancellationToken cancellation = default);

    /// <summary>Recreates a suite from a backup folder.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="location">The folder.</param>
    /// <param name="caller">Who asks.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<string> Recreate(string folder, string location, Caller caller, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="database">The databases.</param>
/// <param name="worker">The worker.</param>
/// <param name="folders">The suite folders.</param>
/// <param name="access">The permissions.</param>
/// <param name="disk">What Dev's account may do.</param>
/// <param name="upgrade">Carries older suites over.</param>
/// <param name="notifier">The notifications.</param>
/// <param name="releases">The releases.</param>
/// <param name="actions">The actions.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
internal sealed class Backups(IStore store, IDatabase database, IWorkerClient worker, ISuiteFolders folders, IAccess access, IAccessUpgrade upgrade, INotifier notifier, IReleases releases, IActions actions, TimeProvider time, ILogger<Backups> logger, IFolderAccess disk) : IBackups
{
    private readonly SemaphoreSlim one = new(1, 1);
    private readonly int kept = 7;
    private readonly string[] copied = ["releases", "attachments", "runs"];

    private sealed record Named(string Suite, Dictionary<string, (string UrlId, int NextNumber)> Products);

    private sealed record Kept(Dictionary<string, string> Keys, Dictionary<string, string> Secrets);

    /// <inheritdoc />
    public IReadOnlyList<string> List(string backupLocation, string suiteId)
    {
        if (backupLocation.Length == 0)
        {
            return [];
        }

        string folder = Path.Combine(backupLocation, suiteId);
        try
        {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateDirectories(folder).Where(path => File.Exists(Path.Combine(path, "suite.db"))).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal).Reverse()]
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <inheritdoc />
    public async Task Make(string suiteId, CancellationToken cancellation = default)
    {
        await one.WaitAsync(cancellation);
        try
        {
            (SuiteRef Suite, string Destination)? target = await store.Run(
                () =>
                {
                    if (store.Suite(suiteId) is not { } suite || suite.Data.BackupLocation.Length == 0)
                    {
                        return ((SuiteRef, string)?)null;
                    }

                    suite.Data.LastBackupTry = time.GetUtcNow();
                    return (suite.Ref, suite.Data.BackupLocation);
                },
                cancellation);
            if (target is not var (reference, location))
            {
                return;
            }

            string folder = Path.Combine(location, suiteId, time.GetUtcNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture));
            string? error = null;
            try
            {
                Directory.CreateDirectory(folder);
                // Large files that did not change since the newest earlier backup are shared with it.
                string? previous = List(location, suiteId).Select(name => Path.Combine(location, suiteId, name)).FirstOrDefault(other => other != folder);
                await worker.Send(new BackUpSuite { Suite = reference, Destination = folder, Previous = previous }, cancellation);
                foreach (string name in copied)
                {
                    Paths.Copy(Path.Combine(reference.Location, name), Path.Combine(folder, name), previous is null ? null : Path.Combine(previous, name));
                }

                // The records go last: a folder with them is a whole backup.
                string records = Path.Combine(folder, "records");
                Directory.CreateDirectory(records);
                await database.Copy(Path.Combine(reference.Location, "suite.db"), Path.Combine(records, "suite.db"), cancellation);
                await Scrub(suiteId, records, cancellation);
                File.Move(Path.Combine(records, "suite.db"), Path.Combine(folder, "suite.db"));
                Paths.Delete(records);
                foreach (string old in List(location, suiteId).Skip(kept))
                {
                    Paths.Delete(Path.Combine(location, suiteId, old));
                }
            }
            catch (Exception exception) when (exception is DevException or IOException or UnauthorizedAccessException or SqliteException)
            {
                logger.LogWarning(exception, "Backing up the suite {Suite} failed.", suiteId);
                error = exception.Message;
                try
                {
                    Paths.Delete(folder);
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
                {
                    logger.LogDebug(failure, "The unfinished backup stays.");
                }
            }

            await store.Run(
                () =>
                {
                    if (store.Suite(suiteId) is not { } suite)
                    {
                        return;
                    }

                    if (error is not null && suite.Data.BackupError is null)
                    {
                        notifier.Notify(
                            access.Actual<IReadOnlyList<string>>(() => [.. suite.Data.Members.Keys.Where(id => access.IsOwner(suite.Data, id))]),
                            $"{suite.Data.Name}: the backup failed",
                            error,
                            $"suites/{suite.Id}");
                    }

                    suite.Data.BackupError = error;
                    suite.Data.LastBackup = error is null ? time.GetUtcNow() : suite.Data.LastBackup;
                },
                cancellation);
        }
        finally
        {
            one.Release();
        }
    }

    /// <inheritdoc />
    public async Task Restore(string suiteId, string backup, CancellationToken cancellation = default)
    {
        await one.WaitAsync(cancellation);
        try
        {
            (SuiteRef reference, string source, string location, int hours, Named named, Kept kept) = await store.Run(
                () =>
                {
                    SuiteState suite = store.Suite(suiteId) ?? throw DevException.Missing("The suite");
                    if (suite.Jobs.Count > 0 || suite.Imports.Any(import => import.Problem is null) || suite.Releases.Any(release => release.JobId is not null))
                    {
                        throw new DevException("Wait until no work runs in the suite.");
                    }

                    if (!List(suite.Data.BackupLocation, suiteId).Contains(backup))
                    {
                        throw DevException.Missing("The backup");
                    }

                    return (suite.Ref, Path.Combine(suite.Data.BackupLocation, suiteId, backup), suite.Data.BackupLocation, suite.Data.BackupHours,
                        new Named(suite.Data.UrlId, suite.Products.ToDictionary(product => product.Id, product => (product.UrlId, product.NextNumber))),
                        new Kept(
                            suite.Data.Engines.Where(engine => engine.ApiKey is not null).ToDictionary(engine => engine.Id, engine => engine.ApiKey!),
                            suite.Products.SelectMany(product => product.Secrets).ToDictionary(secret => secret.Id, secret => secret.Value)));
                },
                cancellation);
            await worker.Send(new RestoreSuiteData { Suite = reference, Source = source }, cancellation);
            Bring(source, reference.Location);
            await store.Reload(suiteId, cancellation);
            await store.Run(
                () =>
                {
                    SuiteState suite = store.Suite(suiteId)!;
                    Settle(suite);
                    suite.Data.BackupLocation = location;
                    suite.Data.BackupHours = hours;
                    Keep(suite, named);
                    Keep(suite, kept);
                },
                cancellation);
        }
        finally
        {
            one.Release();
        }
    }

    /// <inheritdoc />
    public async Task<string> Recreate(string folder, string location, Caller caller, CancellationToken cancellation = default)
    {
        PortalUser user = caller.Require();
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string suiteId = Path.GetFileName(Path.GetDirectoryName(folder)) ?? "";
        if (disk.IsBlocked(folder, false))
        {
            throw disk.Refused(folder);
        }

        if (!File.Exists(Path.Combine(folder, "suite.db")))
        {
            throw new DevException("That folder holds no backup. Choose the folder of one backup, named by its time.");
        }

        string target = await store.Run(
            // One whose folder is gone, as with a lost drive, is still remembered but not there.
            () => store.Suite(suiteId) is null
                ? folders.Prepare(location, "restored", suiteId)
                : throw new DevException("That suite is here already. Restore it from its settings."),
            cancellation);
        await one.WaitAsync(cancellation);
        try
        {
            Bring(folder, target);
            SuiteState read = new(suiteId, target);
            await database.Load(read.File, read.All, cancellation);
            upgrade.Apply(read);

            // Only those the suite belonged to, or a portal admin, may bring its contents back.
            if (read.Data.Name.Length == 0 || (!user.IsAdmin && !access.IsOwner(read.Data, user.Id)))
            {
                folders.Delete(target);
                throw DevException.Forbidden("Only an owner of the suite in that backup, or a portal admin, can restore it.");
            }

            await worker.Send(new RestoreSuiteData { Suite = read.Ref, Source = folder }, cancellation);
            await store.Run(() => store.Global.Suites.Add(new() { Id = suiteId, Location = target }), cancellation);
            bool isRenamed = await store.Reload(suiteId, cancellation);
            await store.Run(
                () =>
                {
                    SuiteState suite = store.Suite(suiteId)!;
                    Settle(suite);
                    suite.Data.Invites.Clear();
                    if (isRenamed)
                    {
                        notifier.Notify([user.Id], $"{suite.Data.Name}: new URL ID", "Another suite has its old one now.", $"suites/{suite.Id}");
                    }
                },
                cancellation);
            return suiteId;
        }
        finally
        {
            one.Release();
        }
    }

    // Keys and secrets are not in a backup, so that whoever gets hold of one cannot use them.
    private async Task Scrub(string suiteId, string folder, CancellationToken cancellation)
    {
        SuiteState copy = new(suiteId, folder);
        await database.Load(copy.File, copy.All, cancellation);
        foreach (EngineData engine in copy.Data.Engines.Where(engine => engine.ApiKey is not null))
        {
            engine.ApiKey = null;
            engine.NeedsKey = true;
        }

        foreach (ProductData product in copy.Products)
        {
            foreach (SecretData secret in product.Secrets)
            {
                secret.Value = "";
            }
        }

        List<DocumentWrite> writes = [.. copy.All.SelectMany(documents => documents.Commit())];
        if (writes.Count > 0)
        {
            await database.Save(copy.File, writes);
        }

        await database.Compact(copy.File, cancellation);
    }

    // What a suite still has when it is restored in place is not asked for again.
    private void Keep(SuiteState suite, Kept kept)
    {
        foreach (EngineData engine in suite.Data.Engines.Where(engine => engine.NeedsKey))
        {
            if (kept.Keys.TryGetValue(engine.Id, out string? key))
            {
                engine.ApiKey = key;
                engine.NeedsKey = false;
            }
        }

        foreach (SecretData secret in suite.Products.SelectMany(product => product.Secrets).Where(secret => secret.Value.Length == 0))
        {
            secret.Value = kept.Secrets.GetValueOrDefault(secret.Id, "");
        }
    }

    // Addresses are of now, not of when the backup was made, and a number once given is not given again.
    private void Keep(SuiteState suite, Named named)
    {
        suite.Data.UrlId = named.Suite;
        HashSet<string> used = [.. named.Products.Values.Select(product => product.UrlId)];
        foreach (ProductData product in suite.Products)
        {
            if (named.Products.TryGetValue(product.Id, out (string UrlId, int NextNumber) kept))
            {
                product.UrlId = kept.UrlId;
                product.NextNumber = Math.Max(product.NextNumber, kept.NextNumber);
            }
            else if (used.Contains(product.UrlId))
            {
                product.UrlId = Ids.New();
            }
        }
    }

    private void Bring(string backup, string location)
    {
        foreach (string name in copied)
        {
            Paths.Delete(Path.Combine(location, name));
            Paths.Copy(Path.Combine(backup, name), Path.Combine(location, name));
        }

        File.Copy(Path.Combine(backup, "suite.db"), Path.Combine(location, "suite.db"), true);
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
            change.TitleJobId = null;
            change.MoveEngineId = null;
            if (change.State == ChangeState.Working)
            {
                change.State = ChangeState.Paused;
                change.Interrupted = true;
                change.Pause = new() { Reason = "Restored from a backup" };
            }
        }

        foreach (ReleaseData release in suite.Releases.Where(release => release.JobId is not null).ToList())
        {
            releases.Fail(suite, release, "Restored from a backup.");
        }

        foreach (RunData run in suite.Runs.Where(run => run.State is RunState.Waiting or RunState.Running).ToList())
        {
            actions.Finish(suite, run, false, "Restored from a backup.");
        }
    }
}
