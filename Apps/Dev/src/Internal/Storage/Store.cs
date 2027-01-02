namespace Markwardt.Portal.Dev;

/// <summary>
/// Everything Dev knows, in memory and written through. All reading and changing happens in <see cref="Run{T}" />,
/// one at a time; what is changed is saved at the end of it, and undone when it throws. Only the documents it was
/// handed are compared, so none may be altered later or outside.
/// </summary>
internal interface IStore
{
    /// <summary>What is kept for all of Dev; only within <see cref="Run{T}" />.</summary>
    GlobalState Global { get; }

    /// <summary>The loaded suites; only within <see cref="Run{T}" />.</summary>
    IEnumerable<SuiteState> Suites { get; }

    /// <summary>A loaded suite.</summary>
    /// <param name="id">The suite.</param>
    /// <returns>The suite, or null.</returns>
    SuiteState? Suite(string? id);

    /// <summary>Does something with the state.</summary>
    /// <param name="action">What to do.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>What it returned.</returns>
    Task<T> Run<T>(Func<T> action, CancellationToken cancellation = default);

    /// <summary>Does something with the state.</summary>
    /// <param name="action">What to do.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>A task.</returns>
    Task Run(Action action, CancellationToken cancellation = default);

    /// <summary>Does something once the change under way is saved, outside the lock; the same thing only once.</summary>
    /// <param name="action">What to do.</param>
    void Defer(Func<CancellationToken, Task> action);

    /// <summary>Adds a suite; only within <see cref="Run{T}" />.</summary>
    /// <param name="id">The suite.</param>
    /// <param name="location">The folder of its records, as the portal gave it.</param>
    /// <returns>The empty suite.</returns>
    SuiteState Create(string id, string location);

    /// <summary>Does something with the file of what is kept for all of Dev while nothing else reads or writes it.</summary>
    /// <param name="action">What to do with the file, which need not be there.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>A task.</returns>
    Task Hold(Func<string, Task> action, CancellationToken cancellation = default);

    /// <summary>Forgets a suite, leaving its files; only within <see cref="Run{T}" />.</summary>
    /// <param name="id">The suite.</param>
    void Remove(string id);

    /// <summary>Reads a suite's records again, after its database was replaced.</summary>
    /// <param name="id">The suite.</param>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>A task.</returns>
    Task Reload(string id, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="portal">The portal, for the data folder.</param>
/// <param name="database">The databases.</param>
/// <param name="urlIds">The URL IDs.</param>
/// <param name="rolling">The lines nobody chooses.</param>
/// <param name="upgrade">Carries older suites over.</param>
/// <param name="agentUpgrade">Carries suites over to agents.</param>
/// <param name="levelUpgrade">Makes agents of the levels agents had.</param>
/// <param name="cycleUpgrade">Makes missions of the cycles that had a prompt.</param>
/// <param name="imageUpgrade">Gives image engines their two models.</param>
/// <param name="folders">Where the suites are.</param>
/// <param name="versions">Tells pages what changed.</param>
/// <param name="topics">Says what a write touches.</param>
/// <param name="logger">The log.</param>
internal sealed class Store([FromKeyedServices(DevModule.Key)] IPortal portal, IDatabase database, IUrlIds urlIds, IRollingLines rolling, IAccessUpgrade upgrade, IAgentUpgrade agentUpgrade, ILevelUpgrade levelUpgrade, ICycleUpgrade cycleUpgrade, IImageModelUpgrade imageUpgrade, ISuiteFolders folders, IVersions versions, ITopics topics, ILogger<Store> logger) : IStore
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, SuiteState> suites = [];
    private readonly List<Func<CancellationToken, Task>> deferred = [];
    private readonly HashSet<string> fresh = [];
    private readonly HashSet<string> missing = [];
    private GlobalState global = new();
    private bool isLoaded;

    // Whether what is loaded was carried over as far as it can only be once the running version stays.
    private bool isCarried;

    /// <inheritdoc />
    public GlobalState Global => global;

    /// <inheritdoc />
    public IEnumerable<SuiteState> Suites => suites.Values;

    private string GlobalFile => Path.Combine(portal.DataFolder, "dev.db");

    /// <inheritdoc />
    public SuiteState? Suite(string? id)
        => id is null ? null : suites.GetValueOrDefault(id);

    /// <inheritdoc />
    public async Task<T> Run<T>(Func<T> action, CancellationToken cancellation = default)
    {
        T result;
        List<Func<CancellationToken, Task>> after;
        await gate.WaitAsync(cancellation);
        try
        {
            await Load(cancellation);
            if (await Refresh(cancellation))
            {
                // Saved at once, as what is rolled back later goes back to what is stored.
                await Save();
            }

            await Carry();

            Dictionary<string, SuiteState> before = new(suites);
            try
            {
                result = action();
            }
            catch
            {
                suites.Clear();
                foreach ((string id, SuiteState suite) in before)
                {
                    suites[id] = suite;
                }

                Rollback();
                deferred.Clear();
                throw;
            }

            await Save();
            after = [.. deferred];
            deferred.Clear();
        }
        finally
        {
            gate.Release();
        }

        foreach (Func<CancellationToken, Task> next in after)
        {
            try
            {
                await next(CancellationToken.None);
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Work after a change failed.");
            }
        }

        return result;
    }

    /// <inheritdoc />
    public Task Run(Action action, CancellationToken cancellation = default)
        => Run(
            () =>
            {
                action();
                return true;
            },
            cancellation);

    /// <inheritdoc />
    public void Defer(Func<CancellationToken, Task> action)
    {
        if (!deferred.Contains(action))
        {
            deferred.Add(action);
        }
    }

    /// <inheritdoc />
    public SuiteState Create(string id, string location)
    {
        SuiteState suite = new(id, location);

        // A new suite has nothing to carry over.
        suite.Data.AgentsVersion = LevelUpgrade.Version;
        suite.Data.CyclesVersion = CycleUpgrade.Version;
        suites[id] = suite;
        fresh.Add(id);
        global.Suites.Add(new() { Id = id });
        return suite;
    }

    /// <inheritdoc />
    public void Remove(string id)
    {
        suites.Remove(id);
        fresh.Remove(id);
        global.Suites.Remove(id);
    }

    /// <inheritdoc />
    public async Task Reload(string id, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            if (global.Suites.Find(id) is { IsOld: false } entry)
            {
                SuiteState suite = new(entry.Id, "");
                if (!await folders.Resolve(suite, cancellation) || !File.Exists(suite.File))
                {
                    suites.Remove(id);
                    throw new DevException("The suite cannot be reached.", 503);
                }

                await database.Load(suite.File, suite.All, cancellation);
                suites[id] = suite;
                Settle(suite);
                await Save();
                await Carry();
                versions.Raise();
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task Hold(Func<string, Task> action, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            Directory.CreateDirectory(portal.DataFolder);
            await action(GlobalFile);

            // It may have been replaced, so everything is read again.
            suites.Clear();
            isLoaded = false;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task Load(CancellationToken cancellation = default)
    {
        if (isLoaded)
        {
            return;
        }

        global = new();
        suites.Clear();
        fresh.Clear();
        isCarried = false;
        Directory.CreateDirectory(portal.DataFolder);
        await database.Load(GlobalFile, global.All, cancellation);
        await Refresh(cancellation);
        await Find(cancellation);

        // Saved at once: what is rolled back later goes back to what is stored.
        await Save();

        // In maintenance nothing is written, so it is all read again afterwards.
        isLoaded = !portal.InMaintenance;
    }

    // The portal moves folders, and a drive comes and goes, so where each suite is gets looked up every time.
    private async Task<bool> Refresh(CancellationToken cancellation = default)
    {
        bool isRead = false;
        foreach (SuiteEntry entry in global.Suites.Peek().Where(entry => !entry.IsOld).ToList())
        {
            bool isLoadedAlready = suites.TryGetValue(entry.Id, out SuiteState? suite);
            suite ??= new(entry.Id, "");
            if (!await folders.Resolve(suite, cancellation) || !File.Exists(suite.File))
            {
                if (missing.Add(entry.Id))
                {
                    logger.LogWarning("The suite {Suite} is not there, such as when its drive is not mounted.", entry.Id);
                }

                if (suites.Remove(entry.Id))
                {
                    versions.Raise();
                }

                continue;
            }

            if (!isLoadedAlready)
            {
                await database.Load(suite.File, suite.All, cancellation);
                suites[entry.Id] = suite;
                Settle(suite);
                isRead = true;
                if (missing.Remove(entry.Id))
                {
                    versions.Raise();
                }
            }
        }

        return isRead;
    }

    // Suites in the Spaces that the list does not name, as after an older list was restored.
    private async Task Find(CancellationToken cancellation = default)
    {
        IReadOnlyList<string> items;
        try
        {
            items = await portal.Spaces.Items(DataGroups.Repositories, cancellation);
        }
        catch (PortalSpaceException exception)
        {
            logger.LogWarning("The suites could not be looked for: {Message}", exception.Message);
            return;
        }

        foreach (string id in items.Where(id => global.Suites.Find(id) is null && global.DeletedSuites.Find(id) is null))
        {
            SuiteState suite = new(id, "");
            if (!await folders.Resolve(suite, cancellation) || !File.Exists(suite.File))
            {
                continue;
            }

            await database.Load(suite.File, suite.All, cancellation);
            if (suite.Data.Name.Length == 0)
            {
                continue;
            }

            suites[id] = suite;
            global.Suites.Add(new() { Id = id, Name = suite.Data.Name });
            Settle(suite);
            logger.LogInformation("The suite {Suite} was found and is listed again.", id);
        }
    }

    // Apart from the rest, as the previous version could not live with it: until the update stays, it may run again. Each
    // file is written whole, and what an interruption leaves as it was is carried over the next time.
    private async Task Carry()
    {
        if (isCarried || !portal.IsSettled)
        {
            return;
        }

        try
        {
            levelUpgrade.Apply(global);
            imageUpgrade.Apply(global);
            foreach (SuiteState suite in suites.Values)
            {
                levelUpgrade.Apply(suite, global);
                cycleUpgrade.Apply(suite, global);
            }
        }
        catch
        {
            Rollback();
            throw;
        }

        await Save();
        isCarried = true;
    }

    private void Rollback()
    {
        foreach (IDocuments documents in global.All.Concat(suites.Values.SelectMany(suite => suite.All)))
        {
            documents.Rollback();
        }
    }

    private void Settle(SuiteState suite)
    {
        isCarried = false;
        urlIds.Settle(suite, suites.Values);
        rolling.Fill(suite);
        upgrade.Apply(suite);
        agentUpgrade.Apply(suite, global);
        if (global.Suites.Find(suite.Id) is { } entry)
        {
            entry.Name = suite.Name;
        }
    }

    private async Task Save()
    {
        // In maintenance nothing is written; what is left unsaved is saved afterwards.
        if (portal.InMaintenance)
        {
            return;
        }

        HashSet<string> touched = [];
        try
        {
            foreach (SuiteState suite in suites.Values)
            {
                List<(IDocuments Documents, IReadOnlyList<DocumentWrite> Writes)> changes = [.. suite.All.Select(documents => (documents, documents.Changes()))];
                List<DocumentWrite> writes = [.. changes.SelectMany(item => item.Writes)];

                // One whose records have gone, as with a lost drive, is not started anew in their place.
                if (writes.Count > 0 && !fresh.Contains(suite.Id) && !File.Exists(suite.File))
                {
                    continue;
                }

                if (writes.Count > 0)
                {
                    await database.Save(suite.File, writes);
                    fresh.Remove(suite.Id);
                    touched.UnionWith(writes.SelectMany(write => topics.Of(suite, write)));
                }

                // Only what is stored counts as such, so that what could not be written is tried again.
                foreach ((IDocuments documents, IReadOnlyList<DocumentWrite> written) in changes)
                {
                    documents.Settle(written);
                }

                if (writes.Any(write => write.Item is SuiteData) && global.Suites.Find(suite.Id) is { } entry)
                {
                    entry.Name = suite.Name;
                }
            }

            List<(IDocuments Documents, IReadOnlyList<DocumentWrite> Writes)> own = [.. global.All.Select(documents => (documents, documents.Changes()))];
            List<DocumentWrite> all = [.. own.SelectMany(item => item.Writes)];
            if (all.Count > 0)
            {
                await database.Save(GlobalFile, all);
                touched.UnionWith(all.SelectMany(write => topics.Of(null, write)));
            }

            foreach ((IDocuments documents, IReadOnlyList<DocumentWrite> written) in own)
            {
                documents.Settle(written);
            }
        }
        finally
        {
            if (touched.Count > 0)
            {
                versions.Raise(touched);
            }
        }
    }
}
