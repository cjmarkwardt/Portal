namespace Markwardt.Portal.Dev;

/// <summary>Deletes the suites made before the portal had Spaces, which named folders of their own.</summary>
internal interface ILegacyUpgrade
{
    /// <summary>
    /// Deletes them, their files and their backups, once the version now running is staying. What cannot be done is
    /// tried again later.
    /// </summary>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Run(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="portal">The portal, which says whether the update is staying.</param>
/// <param name="store">The state.</param>
/// <param name="database">The databases.</param>
/// <param name="worker">The worker.</param>
/// <param name="link">Tells the runners.</param>
/// <param name="jobs">Has runners drop their copies of changes.</param>
/// <param name="maintenance">Says when nothing is written.</param>
/// <param name="logger">The log.</param>
internal sealed class LegacyUpgrade(IPortal portal, IStore store, IDatabase database, IWorkerClient worker, IRunnerLink link, IJobs jobs, IMaintenance maintenance, ILogger<LegacyUpgrade> logger) : ILegacyUpgrade
{
    private readonly SemaphoreSlim one = new(1, 1);

    // What Dev names what it writes: an identifier, with an ending for some.
    private readonly Regex made = new(@"^[0-9a-f]{32}(\.[a-z0-9]+)?\z");
    private readonly Regex stamp = new(@"^[0-9]{8}-[0-9]{6}-[0-9]{3}\z");

    /// <inheritdoc />
    public async Task Run(CancellationToken cancellation = default)
    {
        if (!portal.IsSettled || maintenance.IsOn)
        {
            return;
        }

        await one.WaitAsync(cancellation);
        try
        {
            List<SuiteEntry> old = await store.Run(() => store.Global.Suites.Where(entry => entry.IsOld).ToList(), cancellation);
            foreach (SuiteEntry entry in old)
            {
                try
                {
                    await Delete(entry.Id, entry.Location, cancellation);
                }
                catch (Exception exception) when (exception is DevException or IOException or UnauthorizedAccessException or SqliteException or JsonException)
                {
                    logger.LogWarning(exception, "The old suite {Suite} in {Location} could not be deleted yet.", entry.Id, entry.Location);
                }
            }
        }
        finally
        {
            one.Release();
        }
    }

    private async Task Delete(string suiteId, string location, CancellationToken cancellation = default)
    {
        SuiteState read = new(suiteId, location);

        // Only a folder whose records are this suite's is touched.
        if (!Path.IsPathFullyQualified(location) || !File.Exists(read.File))
        {
            logger.LogWarning("The old suite {Suite} is not in {Location}, so nothing there is deleted.", suiteId, location);
            return;
        }

        await database.Load(read.File, read.All, cancellation);
        if (read.All[0] is not Documents<SuiteData> records || records.Find(suiteId) is not { } data)
        {
            logger.LogWarning("The folder {Location} holds records of another, so nothing there is deleted.", location);
            return;
        }

        DeleteBackups(suiteId, data);
        await worker.Send(new DeleteSuiteData { Suite = read.Ref }, cancellation);
        foreach (string name in (string[])["releases", "attachments", "runs", "runner", "zips", "dictation"])
        {
            DeleteMade(Path.Combine(location, name));
        }

        foreach (string suffix in (string[])["-wal", "-shm", "-journal", ""])
        {
            File.Delete(read.File + suffix);
        }

        RemoveEmpty(location);
        await store.Run(() => Forget(read), cancellation);
        logger.LogInformation("The old suite {Suite} in {Location} was deleted.", suiteId, location);
    }

    // Only the backups of this suite: folders named by their times, in the folder named by the suite.
    private void DeleteBackups(string suiteId, SuiteData data)
    {
        if (data.BackupLocation.Length == 0 || !Path.IsPathFullyQualified(data.BackupLocation))
        {
            return;
        }

        string folder = Path.Combine(data.BackupLocation, suiteId);
        if (!Directory.Exists(folder))
        {
            // A drive that is away is waited for: a good backup was made, and it is not to be seen.
            if (data.LastBackup is not null)
            {
                throw new IOException($"The backups in {data.BackupLocation} cannot be reached.");
            }

            return;
        }

        foreach (string backup in Directory.EnumerateDirectories(folder).Where(path => stamp.IsMatch(Path.GetFileName(path))).ToList())
        {
            Paths.Delete(backup);
        }

        RemoveEmpty(folder);
    }

    private void DeleteMade(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (string path in Directory.EnumerateFileSystemEntries(folder).Where(path => made.IsMatch(Path.GetFileName(path))).ToList())
        {
            if (Directory.Exists(path))
            {
                Paths.Delete(path);
            }
            else
            {
                File.Delete(path);
            }
        }

        RemoveEmpty(folder);
    }

    private void RemoveEmpty(string folder)
    {
        if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }

    private void Forget(SuiteState suite)
    {
        HashSet<string> addresses =
        [
            $"suites/{suite.Id}",
            .. suite.Products.Select(product => $"products/{product.Id}"),
            .. suite.Changes.Select(change => $"changes/{change.Id}"),
            .. suite.Releases.Select(release => $"releases/{release.Id}"),
            .. suite.Runs.Select(run => $"runs/{run.Id}"),
        ];
        foreach (NotificationData notification in store.Global.Notifications.Where(item => addresses.Contains(item.Url) || item.Url.StartsWith($"suites/{suite.Id}?", StringComparison.Ordinal)).ToList())
        {
            store.Global.Notifications.Remove(notification.Id);
        }

        foreach (OutboxData item in store.Global.Outbox.Where(item => item.Json.Contains(suite.Id, StringComparison.Ordinal)).ToList())
        {
            store.Global.Outbox.Remove(item.Id);
        }

        foreach (ControlData control in store.Global.Controls.Where(control => control.SuiteId == suite.Id || control.Job?.SuiteId == suite.Id).ToList())
        {
            store.Global.Controls.Remove(control.Id);
        }

        foreach (ChangeData change in suite.Changes)
        {
            jobs.Drop(suite, change, false);
        }

        foreach (ReleaseData release in suite.Releases)
        {
            jobs.Drop(suite, release);
        }

        foreach (RunnerData runner in store.Global.Runners.Where(runner => !runner.IsRemoved).ToList())
        {
            runner.Taken.RemoveAll(taken => taken.SuiteId == suite.Id);
            string id = Ids.New();
            link.Queue(new()
            {
                Id = id,
                ComputerId = runner.Id,
                Job = new() { Id = id, Kind = RunnerJobKind.DropSuite, SuiteId = suite.Id, ProductId = "", ProductFolder = "", CopyKey = "" },
            });
        }

        store.Remove(suite.Id);
    }
}
