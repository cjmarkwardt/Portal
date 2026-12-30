namespace Markwardt.Portal.Dev;

/// <summary>
/// Everything Dev knows, in memory and written through. All reading and changing happens in <see cref="Run{T}" />,
/// one at a time; what is changed is saved at the end of it, and undone when it throws.
/// </summary>
internal interface IStore
{
    /// <summary>What is kept for all of Dev; only within <see cref="Run{T}" />.</summary>
    GlobalState Global { get; }

    /// <summary>The loaded suites; only within <see cref="Run{T}" />.</summary>
    IEnumerable<SuiteState> Suites { get; }

    /// <summary>Rises with every change.</summary>
    long Version { get; }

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
    /// <param name="location">Its folder.</param>
    /// <returns>The empty suite.</returns>
    SuiteState Create(string id, string location);

    /// <summary>Forgets a suite, leaving its files; only within <see cref="Run{T}" />.</summary>
    /// <param name="id">The suite.</param>
    void Remove(string id);

    /// <summary>Reads a suite's records again, after its database was replaced.</summary>
    /// <param name="id">The suite.</param>
    /// <param name="cancellation">Cancels the read.</param>
    /// <returns>Whether its URL ID was taken by another meanwhile and has been replaced.</returns>
    Task<bool> Reload(string id, CancellationToken cancellation = default);

    /// <summary>Waits until there is something newer than a version, or a while.</summary>
    /// <param name="after">The version seen.</param>
    /// <param name="wait">How long at most.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>The version now.</returns>
    Task<long> Wait(long after, TimeSpan wait, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="portal">The portal, for the data folder.</param>
/// <param name="database">The databases.</param>
/// <param name="urlIds">The URL IDs.</param>
/// <param name="rolling">The lines nobody chooses.</param>
/// <param name="upgrade">Carries older suites over.</param>
/// <param name="agentUpgrade">Carries suites over to agents.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
internal sealed class Store(IPortal portal, IDatabase database, IUrlIds urlIds, IRollingLines rolling, IAccessUpgrade upgrade, IAgentUpgrade agentUpgrade, TimeProvider time, ILogger<Store> logger) : IStore
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly Dictionary<string, SuiteState> suites = [];
    private readonly List<Func<CancellationToken, Task>> deferred = [];
    private GlobalState global = new();
    private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long version = time.GetUtcNow().ToUnixTimeMilliseconds();
    private bool isLoaded;

    /// <inheritdoc />
    public GlobalState Global => global;

    /// <inheritdoc />
    public IEnumerable<SuiteState> Suites => suites.Values;

    /// <inheritdoc />
    public long Version => Interlocked.Read(ref version);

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

                foreach (IDocuments documents in global.All.Concat(suites.Values.SelectMany(suite => suite.All)))
                {
                    documents.Rollback();
                }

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
        suite.Data.AgentsVersion = 1;
        suites[id] = suite;
        global.Suites.Add(new() { Id = id, Location = location });
        return suite;
    }

    /// <inheritdoc />
    public void Remove(string id)
    {
        suites.Remove(id);
        global.Suites.Remove(id);
    }

    /// <inheritdoc />
    public async Task<bool> Reload(string id, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            bool isTaken = false;
            if (global.Suites.Find(id) is { } entry)
            {
                SuiteState suite = new(entry.Id, entry.Location);
                await database.Load(suite.File, suite.All, cancellation);
                suites[id] = suite;
                isTaken = urlIds.Settle(suite, suites.Values);
                rolling.Fill(suite);
                upgrade.Apply(suite);
                agentUpgrade.Apply(suite, global);
                await Save();
                Bump();
            }

            return isTaken;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<long> Wait(long after, TimeSpan wait, CancellationToken cancellation = default)
    {
        Task next = changed.Task;
        if (Version == after)
        {
            await Task.WhenAny(next, Task.Delay(wait, cancellation));
            cancellation.ThrowIfCancellationRequested();
        }

        return Version;
    }

    private async Task Load(CancellationToken cancellation = default)
    {
        if (isLoaded)
        {
            return;
        }

        global = new();
        Directory.CreateDirectory(portal.DataFolder);
        await database.Load(GlobalFile, global.All, cancellation);
        foreach (SuiteEntry entry in global.Suites)
        {
            SuiteState suite = new(entry.Id, entry.Location);
            if (!File.Exists(suite.File))
            {
                logger.LogWarning("The suite in {Location} is not there, such as when its drive is not mounted.", entry.Location);
                continue;
            }

            await database.Load(suite.File, suite.All, cancellation);
            suites[entry.Id] = suite;
        }

        foreach (SuiteState suite in suites.Values)
        {
            urlIds.Settle(suite, suites.Values);
            rolling.Fill(suite);
            upgrade.Apply(suite);
            agentUpgrade.Apply(suite, global);
        }

        // Saved at once: what is rolled back later goes back to what is stored.
        await Save();
        isLoaded = true;
    }

    private async Task Save()
    {
        bool isChanged = false;
        foreach (SuiteState suite in suites.Values)
        {
            List<DocumentWrite> writes = [.. suite.All.SelectMany(documents => documents.Commit())];
            if (writes.Count > 0)
            {
                isChanged = true;
                Directory.CreateDirectory(suite.Location);
                await database.Save(suite.File, writes);
            }
        }

        List<DocumentWrite> own = [.. global.All.SelectMany(documents => documents.Commit())];
        if (own.Count > 0)
        {
            await database.Save(GlobalFile, own);
        }

        // Bookkeeping of the queues is nothing anyone looks at.
        if (isChanged || own.Any(write => write.Kind is not "outbox" and not "control" and not "meta" and not "computer"))
        {
            Bump();
        }
    }

    private void Bump()
    {
        Interlocked.Increment(ref version);
        TaskCompletionSource previous = changed;
        changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        previous.SetResult();
    }
}
