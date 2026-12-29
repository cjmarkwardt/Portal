namespace Markwardt.Portal.Dev;

/// <summary>Does what is due at a time: resuming, loops, change cycles, merges, lock expiry, invites and backups.</summary>
internal interface IScheduler
{
    /// <summary>Does everything due now.</summary>
    /// <param name="cancellation">Cancels it.</param>
    /// <returns>A task, which ends once backups that were due are started.</returns>
    Task Tick(CancellationToken cancellation = default);

    /// <summary>Waits for the backups started by ticks.</summary>
    /// <returns>A task.</returns>
    Task Settle();
}

/// <inheritdoc />
internal sealed class Scheduler : IScheduler
{
    private readonly TimeSpan inviteEvery = TimeSpan.FromMinutes(1);
    private readonly TimeSpan usageEvery = TimeSpan.FromMinutes(5);
    private readonly IStore store;
    private readonly IEngines engines;
    private readonly IChangeMachine machine;
    private readonly IChangeFactory changes;
    private readonly IDependencies dependencies;
    private readonly IPins pins;
    private readonly IBriefs briefs;

    private readonly ILocalEngines local;

    private readonly TimeSpan untaken = TimeSpan.FromMinutes(5);

    private readonly TimeSpan silent = TimeSpan.FromMinutes(2);
    private readonly IAccess access;
    private readonly IEngineLimits limits;
    private readonly IInvites invites;
    private readonly IBackups backups;
    private readonly IPeople people;
    private readonly IWorkerClient worker;
    private readonly IActions actions;
    private readonly TimeProvider time;
    private readonly ILogger<Scheduler> logger;
    private DateTimeOffset invitesAt;
    private DateTimeOffset usageAt;
    private readonly TimeSpan tidyEvery = TimeSpan.FromHours(1);

    private readonly TimeSpan idleAfter = TimeSpan.FromDays(14);

    private readonly IRunnerService runners;

    private DateTimeOffset tidyAt;

    private Task tidying = Task.CompletedTask;

    private Task backing = Task.CompletedTask;

    /// <summary>Creates it.</summary>
    /// <param name="store">The state.</param>
    /// <param name="machine">The change states.</param>
    /// <param name="changes">The changes.</param>
    /// <param name="briefs">What the AI is given.</param>
    /// <param name="access">The permissions.</param>
    /// <param name="limits">The engine limits.</param>
    /// <param name="invites">The invites.</param>
    /// <param name="backups">The backups.</param>
    /// <param name="people">The users.</param>
    /// <param name="worker">The worker.</param>
    /// <param name="actions">The runs.</param>
    /// <param name="time">The clock.</param>
    /// <param name="logger">Reports failures.</param>
    /// <param name="dependencies">What changes wait on.</param>
    /// <param name="pins">Records where changes start.</param>
    /// <param name="engines">The suite's engines.</param>
    /// <param name="local">The local engines.</param>
    /// <param name="runners">The runners.</param>
    public Scheduler(IStore store, IChangeMachine machine, IChangeFactory changes, IBriefs briefs, IAccess access, IEngineLimits limits, IInvites invites, IBackups backups, IPeople people, IWorkerClient worker, IActions actions, TimeProvider time, ILogger<Scheduler> logger, IDependencies dependencies, IPins pins, IEngines engines, ILocalEngines local, IRunnerService runners)
    {
        this.engines = engines;
        this.local = local;
        this.store = store;
        this.machine = machine;
        this.changes = changes;
        this.dependencies = dependencies;
        this.briefs = briefs;
        this.access = access;
        this.limits = limits;
        this.invites = invites;
        this.backups = backups;
        this.people = people;
        this.worker = worker;
        this.actions = actions;
        this.time = time;
        this.logger = logger;
        this.pins = pins;
        this.runners = runners;
    }

    /// <inheritdoc />
    public async Task Tick(CancellationToken cancellation = default)
    {
        DateTimeOffset now = time.GetUtcNow();
        await people.Refresh(cancellation: cancellation);
        if (now >= invitesAt)
        {
            invitesAt = now + inviteEvery;
            await invites.Sync(cancellation);
        }

        if (now >= usageAt)
        {
            usageAt = now + usageEvery;
            await ReadUsage(cancellation);
        }

        List<string> due = await store.Run(
            () =>
            {
                foreach (SuiteState suite in store.Suites.ToList())
                {
                    ExpireLocks(suite);
                    Try(() => local.Prune(suite));
                    Try(() => Lost(suite));
                    Try(() => actions.Sweep(suite));
                    Try(() => runners.Sweep(suite));
                    if (suite.Data.State == LifeState.Active)
                    {
                        // One thing that cannot be done must not hold back the rest.
                        foreach (ChangeData change in suite.Changes.Where(change => IsActive(suite, change)).ToList())
                        {
                            Try(() => Resume(suite, change));
                            Try(() => machine.Loop(suite, change));
                        }

                        foreach (ProductData product in suite.Products.Where(product => product.State == LifeState.Active).ToList())
                        {
                            foreach (CycleData cycle in product.Cycles.Where(cycle => !cycle.IsPaused).ToList())
                            {
                                Try(() => Run(suite, product, cycle));
                            }
                        }
                    }

                    Try(() => pins.Fill(suite));
                    Try(() => machine.Unblock(suite));
                    Try(() => machine.PumpMerges(suite));
                }

                return store.Suites.Where(suite => IsBackupDue(suite.Data)).Select(suite => suite.Id).ToList();
            },
            cancellation);
        if (due.Count > 0 && backing.IsCompleted)
        {
            backing = BackUp(due, cancellation);
        }

        // Not beside a backup, which reads what tidying removes.
        if (now >= tidyAt && tidying.IsCompleted && backing.IsCompleted)
        {
            tidyAt = now + tidyEvery;
            tidying = Tidy(cancellation);
        }
    }

    /// <inheritdoc />
    public Task Settle()
        => Task.WhenAll(backing, tidying);

    private async Task BackUp(IReadOnlyList<string> suiteIds, CancellationToken cancellation = default)
    {
        foreach (string suiteId in suiteIds)
        {
            try
            {
                await backups.Make(suiteId, cancellation);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Backing up the suite {Suite} failed.", suiteId);
            }
        }
    }

    // Has the worker remove what nothing needs, and the copies of changes left alone for two weeks.
    private async Task Tidy(CancellationToken cancellation = default)
    {
        DateTimeOffset before = time.GetUtcNow() - idleAfter;
        List<(string SuiteId, TidySuite Request, List<(string Id, DateTimeOffset Updated)> Idle)> found = await store.Run(
            () => store.Suites.Select(suite => (
                    suite.Id,
                    new TidySuite
                    {
                        Suite = suite.Ref,
                        Keep = suite.Releases.Where(release => release.Commit is not null)
                            .GroupBy(release => release.ProductId)
                            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(release => release.Commit!).Distinct()]),
                    },
                    suite.Changes.Where(change => change.State is not (ChangeState.Merged or ChangeState.Released or ChangeState.Working or ChangeState.Merging)
                            && change.JobId is null && (change.WorkedOn || change.IsPinned) && change.Updated < before && change.CopyFreed != change.Updated)
                        .Select(change => (change.Id, change.Updated))
                        .ToList()))
                .ToList(),
            cancellation);

        foreach ((string suiteId, TidySuite request, List<(string Id, DateTimeOffset Updated)> idle) in found)
        {
            try
            {
                foreach ((string changeId, DateTimeOffset updated) in idle)
                {
                    if ((await worker.Send(new FreeCopy { Suite = request.Suite, ChangeId = changeId }, cancellation)).IsFreed)
                    {
                        await store.Run(
                            () =>
                            {
                                if (store.Suite(suiteId)?.Changes.Find(changeId) is { } change)
                                {
                                    change.CopyFreed = updated;
                                }
                            },
                            cancellation);
                    }
                }

                await worker.Send(request, cancellation);
            }
            catch (DevException exception)
            {
                logger.LogDebug("The suite {Suite} could not be tidied: {Message}", suiteId, exception.Message);
            }
        }
    }

    private bool IsBackupDue(SuiteData suite)
        => suite.BackupHours > 0 && suite.BackupLocation.Length > 0
            && (suite.LastBackupTry ?? suite.LastBackup) is var last && (last is null || last.Value.AddHours(suite.BackupHours) <= time.GetUtcNow());

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (DevException exception)
        {
            logger.LogWarning("Something due could not be done: {Message}", exception.Message);
        }
    }

    private bool IsActive(SuiteState suite, ChangeData change)
        => suite.Products.Find(change.ProductId)?.State == LifeState.Active && suite.Lines.Find(change.LineId)?.State != LifeState.Retired;

    // A local run that no runner took, or whose runner went quiet, will never end by itself.
    private void Lost(SuiteState suite)
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach (RunData run in suite.Runs.Where(run => !run.IsRemote && run.State is RunState.Waiting or RunState.Running).ToList())
        {
            if (run.Delivered is null && run.Time < now - untaken)
            {
                actions.Finish(suite, run, false, "No runner took the run.");
            }
            else if (run.Delivered is not null && run.Heard < now - silent)
            {
                actions.Finish(suite, run, false, "The runner stopped before the run ended.");
            }
        }
    }

    private void ExpireLocks(SuiteState suite)
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach (PromptData prompt in suite.Changes.SelectMany(change => change.Prepared.Concat(change.Queued)))
        {
            if (prompt.LockedById is not null && prompt.LockedUntil <= now)
            {
                prompt.LockedById = null;
            }
        }
    }

    private void Resume(SuiteState suite, ChangeData change)
    {
        if (change.State != ChangeState.Paused || change.Pause is not { } pause || change.MoveEngineId is not null
            || (pause.ResumeAt is null && pause.BelowUsage is null && !pause.IsLimit) || dependencies.IsHeld(suite, change))
        {
            return;
        }

        if (briefs.EngineOf(suite, change) is not { } engine || engine.NeedsKey || limits.IsOver(engine))
        {
            return;
        }

        if ((pause.ResumeAt is { } at && at > time.GetUtcNow()) || (pause.BelowUsage is { } share && limits.Share(engine) >= share))
        {
            return;
        }

        if (pause.UserId is null || !machine.MayRun(suite, change, pause.UserId))
        {
            pause.ResumeAt = null;
            pause.BelowUsage = null;
            pause.IsLimit = false;
            machine.Note(change, "It no longer resumes by itself: whoever set that may no longer run it.");
            return;
        }

        machine.Resume(suite, change, pause.UserId);
    }

    private void Run(SuiteState suite, ProductData product, CycleData cycle)
    {
        DateTimeOffset now = time.GetUtcNow();
        if ((cycle.MaxRuns is { } max && cycle.Runs >= max) || (cycle.LastStart is { } last && last.AddMinutes(cycle.IntervalMinutes) > now)
            || suite.Changes.Find(cycle.LastChangeId) is { State: ChangeState.Working or ChangeState.Merging })
        {
            return;
        }

        LineData? line = suite.Lines.Find(cycle.LineId);
        List<string> named = cycle.EngineIds.Count > 0 ? cycle.EngineIds : briefs.DefaultEngine(suite, product) is { } usual ? [usual.Id] : [];
        bool MayPut(EngineData engine) => access.MayUse(suite.Data, cycle.UserId, engine, product);

        // In turn from whose it is, so that one that cannot work now is skipped and the turns go on from the next.
        List<(int Index, EngineData Engine)> turns = [.. Enumerable.Range(0, named.Count)
            .Select(step => (cycle.Turn + step) % named.Count)
            .Select(index => (Index: index, Engine: engines.Find(suite, named[index])))
            .Where(item => item.Engine is not null)
            .Select(item => (item.Index, item.Engine!))];
        cycle.Problem = line is null ? "Its line is gone."
            : line.State == LifeState.Retired ? "Its line is retired."
            : turns.Count == 0 ? cycle.EngineIds.Count > 0 ? "Its engines are gone." : "There is no default engine."
            : people.Find(cycle.UserId) is null || !access.Has(suite.Data, cycle.UserId, PermissionKeys.RunAi, product) || !turns.Any(item => MayPut(item.Engine))
                ? "Whoever set it up may no longer run it."
            : cycle.AutoMerge && !access.Has(suite.Data, cycle.UserId, PermissionKeys.Merge, product) ? "Whoever set it up may no longer merge."
            : null;
        if (cycle.Problem is not null)
        {
            return;
        }

        (int turn, EngineData? chosen) = turns.FirstOrDefault(item => MayPut(item.Engine) && engines.IsReady(item.Engine) && !limits.IsOver(item.Engine));
        if (chosen is null)
        {
            return;
        }

        ChangeData change = changes.Create(suite, product, cycle.LineId, cycle.UserId, cycle.Text, [], "", []);
        change.EngineId = chosen.Id;
        cycle.Turn = (turn + 1) % named.Count;
        cycle.Runs++;
        cycle.LastStart = now;
        cycle.LastChangeId = change.Id;
        change.CycleId = cycle.Id;
        change.Title = $"{cycle.Name} {cycle.Runs}";
        change.HasOwnTitle = true;
        change.AutoComplete = cycle.AutoComplete;
        change.AutoCompleteBy = cycle.AutoComplete ? cycle.UserId : null;
        change.AutoMerge = cycle.AutoMerge;
        change.AutoMergeBy = cycle.AutoMerge ? cycle.UserId : null;
        machine.Prompt(suite, change, new() { Id = Ids.New(), Text = cycle.Text, AuthorId = cycle.UserId, UserId = cycle.UserId }, false);
        machine.Title(suite, change);
    }

    // What a paused change waits on is asked of the provider, since nothing else runs to report it.
    private async Task ReadUsage(CancellationToken cancellation = default)
    {
        List<(string SuiteId, string EngineId, GetUsage Request)> ask = await store.Run(
            () => store.Suites.SelectMany(suite => suite.Changes
                    .Where(change => change.State == ChangeState.Paused && change.Pause is { } pause && (pause.IsLimit || pause.BelowUsage is not null))
                    .Select(change => briefs.EngineOf(suite, change))
                    .OfType<EngineData>()
                    .Where(engine => !engine.IsLocal && !engine.NeedsKey && engine.ApiKey is null && engine.Provider is ProviderKind.Claude or ProviderKind.Codex)
                    .Distinct()
                    .Select(engine => (suite.Id, engine.Id, new GetUsage { Engine = new() { EngineId = engine.Id, Provider = engine.Provider, SignIn = engine.SignInId } })))
                .ToList(),
            cancellation);
        foreach ((string suiteId, string engineId, GetUsage request) in ask)
        {
            try
            {
                EngineUsage usage = await worker.Send(request, cancellation);
                await store.Run(
                    () =>
                    {
                        if (store.Suite(suiteId)?.Data.Engines.FirstOrDefault(engine => engine.Id == engineId) is { } engine)
                        {
                            limits.Record(engine, 0, usage.Windows);
                        }
                    },
                    cancellation);
            }
            catch (DevException exception)
            {
                logger.LogDebug("Usage could not be read: {Message}", exception.Message);
            }
        }
    }
}
