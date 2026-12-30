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
    private readonly TimeSpan untaken = TimeSpan.FromMinutes(5);
    private readonly TimeSpan silent = TimeSpan.FromMinutes(2);
    private readonly TimeSpan tidyEvery = TimeSpan.FromHours(1);
    private readonly TimeSpan idleAfter = TimeSpan.FromDays(14);
    private readonly IStore store;
    private readonly IEngines engines;
    private readonly IAgents agents;
    private readonly IRemovals removals;
    private readonly IChangeMachine machine;
    private readonly IChangeFactory changes;
    private readonly IDependencies dependencies;
    private readonly IPins pins;
    private readonly IReleases releases;
    private readonly IAccess access;
    private readonly IEngineLimits limits;
    private readonly IInvites invites;
    private readonly IBackups backups;
    private readonly IPeople people;
    private readonly IWorkerClient worker;
    private readonly IActions actions;
    private readonly IRunnerService runners;
    private readonly IRunnerAsks asks;
    private readonly IRunnerLink link;
    private readonly INotifier notifier;
    private readonly TimeProvider time;
    private readonly ILogger<Scheduler> logger;
    private DateTimeOffset invitesAt;
    private DateTimeOffset usageAt;
    private DateTimeOffset tidyAt;
    private Task tidying = Task.CompletedTask;
    private Task backing = Task.CompletedTask;
    private Task reading = Task.CompletedTask;

    /// <summary>Creates it.</summary>
    /// <param name="store">The state.</param>
    /// <param name="machine">The change states.</param>
    /// <param name="changes">The changes.</param>
    /// <param name="releases">The releases.</param>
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
    /// <param name="engines">The engines.</param>
    /// <param name="agents">The agents.</param>
    /// <param name="removals">Takes out agents that may no longer be in a suite.</param>
    /// <param name="runners">The runners.</param>
    /// <param name="asks">What runners are asked.</param>
    /// <param name="link">Which runners are connected.</param>
    /// <param name="notifier">The notifications.</param>
    public Scheduler(IStore store, IChangeMachine machine, IChangeFactory changes, IReleases releases, IAccess access, IEngineLimits limits, IInvites invites, IBackups backups, IPeople people, IWorkerClient worker, IActions actions, TimeProvider time, ILogger<Scheduler> logger, IDependencies dependencies, IPins pins, IEngines engines, IAgents agents, IRemovals removals, IRunnerService runners, IRunnerAsks asks, IRunnerLink link, INotifier notifier)
    {
        this.store = store;
        this.machine = machine;
        this.changes = changes;
        this.releases = releases;
        this.access = access;
        this.limits = limits;
        this.invites = invites;
        this.backups = backups;
        this.people = people;
        this.worker = worker;
        this.actions = actions;
        this.time = time;
        this.logger = logger;
        this.dependencies = dependencies;
        this.pins = pins;
        this.engines = engines;
        this.agents = agents;
        this.removals = removals;
        this.runners = runners;
        this.asks = asks;
        this.link = link;
        this.notifier = notifier;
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

        // A runner may be slow to answer, which holds up nothing else.
        if (now >= usageAt && reading.IsCompleted)
        {
            usageAt = now + usageEvery;
            reading = ReadUsage(cancellation);
        }

        List<string> due = await store.Run(
            () =>
            {
                foreach (SuiteState suite in store.Suites.ToList())
                {
                    ExpireLocks(suite);
                    Try(() => removals.Prune(suite));
                    Try(() => Lost(suite));
                    Try(() => actions.Sweep(suite));
                    Try(() => runners.Lose(suite));
                    Try(() => runners.Sweep(suite));
                    if (suite.Data.State == LifeState.Active)
                    {
                        // One thing that cannot be done must not hold back the rest.
                        foreach (ChangeData change in suite.Changes.Where(change => IsActive(suite, change)).ToList())
                        {
                            Try(() => Resume(suite, change));
                            Try(() => machine.Loop(suite, change));
                            Try(() => Retitle(suite, change));
                        }

                        foreach (ReleaseData release in suite.Releases.Where(release => releases.IsUnderway(release) && release.JobId is null).ToList())
                        {
                            Try(() => releases.Proceed(suite, release));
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
                    Try(() => TellWaits(suite));
                }

                Try(TellOwners);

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
        => Task.WhenAll(backing, tidying, reading);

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
        if (change.State != ChangeState.Paused || change.Pause is not { } pause
            || (pause.ResumeAt is null && pause.BelowUsage is null && !pause.IsLimit) || dependencies.IsHeld(suite, change)
            || agents.Of(suite, change) is not { } pick)
        {
            return;
        }

        AgentUse use = machine.Use(suite, change, pause.UserId);
        if (!agents.HasRoom(suite, pick, use)
            || (pause.ResumeAt is { } at && at > time.GetUtcNow())
            || (pause.BelowUsage is { } share && !IsBelow(agents.Usage(suite, pick, use), share)))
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

    // Usage is shown as a share of the limit that holds, so this is what the page shows.
    private bool IsBelow(LevelUsage usage, double share)
        => usage.Groups.SelectMany(group => group.Engines)
            .Any(engine => engine.IsAvailable && engine.Windows.All(window => window.Percent < share));

    private void Retitle(SuiteState suite, ChangeData change)
    {
        if (change.NeedsTitle && change.TitleJobId is null && change.State is not (ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled))
        {
            machine.Title(suite, change);
        }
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
        List<List<AgentPick>> named = cycle.Picks.Count > 0 ? cycle.Picks : agents.Default(suite, product) is { } usual ? [[usual]] : [];
        List<IReadOnlyList<AgentPick>> mine = [.. named
            .Select(group => (IReadOnlyList<AgentPick>)[.. group.Where(pick => agents.Level(suite, pick) is not null && agents.MayPut(suite, cycle.UserId, pick.AgentId))])
            .Where(group => group.Count > 0)];
        cycle.Problem = line is null ? "Its line is gone."
            : line.State == LifeState.Retired ? "Its line is retired."
            : named.Count == 0 ? "No agent is set."
            : !named.SelectMany(group => group).Any(pick => agents.Level(suite, pick) is not null) ? "Its agents are gone."
            : people.Find(cycle.UserId) is null || !access.Has(suite.Data, cycle.UserId, PermissionKeys.RunAi, product) || mine.Count == 0
                ? "Whoever set it up may no longer run it."
            : cycle.AutoMerge && !access.Has(suite.Data, cycle.UserId, PermissionKeys.Merge, product) ? "Whoever set it up may no longer merge."
            : null;
        if (cycle.Problem is not null
            || agents.Choose(suite, mine, new() { UserId = cycle.UserId, Product = product, Line = line }, $"cycle/{cycle.Id}") is not { } choice)
        {
            return;
        }

        ChangeData change = changes.Create(suite, product, cycle.LineId, cycle.UserId, cycle.Text, [], "", []);
        change.Agent = choice.Pick;
        change.Target = new() { EngineId = choice.Leaf.Engine.Id, Model = choice.Leaf.Model, Effort = choice.Leaf.Effort };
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

    // Hosts are told once when work waits for want of an agent that can take it, until it no longer does.
    private void TellWaits(SuiteState suite)
    {
        if (suite.Data.State != LifeState.Active)
        {
            return;
        }

        HashSet<string> waiting = [];
        foreach (ChangeData change in suite.Changes.Where(change => change.State == ChangeState.Merging && change.JobId is null).ToList())
        {
            Waits(suite, SuiteJobKind.Merge, suite.Products.Find(change.ProductId), waiting);
        }

        foreach (ReleaseData release in suite.Releases.Where(release => releases.IsUnderway(release) && release.JobId is null && release.Stage != ReleaseStage.Building).ToList())
        {
            Waits(suite, SuiteJobKind.Release, suite.Products.Find(release.ProductId), waiting);
        }

        foreach (ChangeData change in suite.Changes.Where(change => change.NeedsTitle && change.TitleJobId is null && change.State == ChangeState.Open).ToList())
        {
            Waits(suite, SuiteJobKind.Titles, suite.Products.Find(change.ProductId), waiting);
        }

        foreach (ChangeData change in suite.Changes.Where(change => change.State == ChangeState.Paused && change.Pause is { IsLimit: true } && IsActive(suite, change)).ToList())
        {
            ProductData product = suite.Products.Find(change.ProductId)!;
            AgentPick? usual = agents.Default(suite, product);
            if ((change.Agent is null || change.Agent == usual) && (usual is null || !agents.IsAvailable(suite, usual, new() { Product = product })))
            {
                waiting.Add("default");
            }
        }

        suite.Data.Notified.IntersectWith(waiting);
        foreach (string key in waiting.Where(key => !suite.Data.Notified.Contains(key)))
        {
            List<string> hosts = [.. suite.Data.Members.Keys.Where(userId => access.Actual(() => access.Has(suite.Data, userId, PermissionKeys.ManageAgents)))];
            string what = key switch
            {
                nameof(SuiteJobKind.Merge) => "A merge waits for an agent",
                nameof(SuiteJobKind.Release) => "A release waits for an agent",
                nameof(SuiteJobKind.Titles) => "Titles and labels wait for an agent",
                _ => "Work waits for the default agent",
            };
            notifier.Notify(hosts, suite.Data.Name, what, $"suites/{suite.Data.UrlId}?tab=agents");
            suite.Data.Notified.Add(key);
        }
    }

    private void Waits(SuiteState suite, SuiteJobKind kind, ProductData? product, HashSet<string> waiting)
    {
        AgentUse use = new() { Product = product };
        if (!agents.Job(suite, kind, product).SelectMany(group => group).Any(pick => agents.IsAvailable(suite, pick, use)))
        {
            waiting.Add(kind.ToString());
        }
    }

    // An owner is told once of an engine that is signed out or lacks its key.
    private void TellOwners()
    {
        foreach (EngineData engine in store.Global.Engines.ToList())
        {
            if (engine.IsUnready && !engine.IsOwnerTold)
            {
                notifier.Notify([engine.OwnerId!], engine.Name, engine.HasKey ? "The engine lacks its API key" : "The engine is signed out", "runner");
            }

            engine.IsOwnerTold = engine.IsUnready;
        }

        foreach (ImageEngineData engine in store.Global.ImageEngines.ToList())
        {
            if (engine.IsUnready && !engine.IsOwnerTold)
            {
                notifier.Notify([engine.OwnerId], engine.Name, "The image engine lacks its API key", "runner");
            }

            engine.IsOwnerTold = engine.IsUnready;
        }
    }

    // What a paused change waits on is asked of its runner, since nothing else runs to report it.
    private async Task ReadUsage(CancellationToken cancellation = default)
    {
        List<(string EngineId, string RunnerId, RunnerQuery Query)> ask = await store.Run(
            () => store.Suites.SelectMany(suite => suite.Changes
                    .Where(change => change.State == ChangeState.Paused && change.Pause is { } pause && (pause.IsLimit || pause.BelowUsage is not null))
                    .SelectMany(change => agents.Of(suite, change) is { } pick ? agents.Leaves(suite, pick).SelectMany(group => group) : []))
                .Select(leaf => leaf.Engine)
                .Where(engine => !engine.HasKey && !engine.IsUnready && engine.Provider is ProviderKind.Claude or ProviderKind.Codex && link.IsOnline(engine.ComputerId!))
                .DistinctBy(engine => engine.Id)
                .Select(engine => (engine.Id, engine.ComputerId!, new RunnerQuery
                {
                    Id = Ids.New(),
                    Kind = RunnerQueryKind.Usage,
                    Place = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "The runner",
                    Provider = engine.Provider,
                    EngineId = engine.Id,
                    SignInId = engine.SignInId,
                }))
                .ToList(),
            cancellation);
        await Task.WhenAll(ask.Select(async item =>
        {
            ReportAnswer answer = await asks.Ask(item.RunnerId, item.Query, cancellation: cancellation);
            if (answer.Usage.Count > 0)
            {
                await store.Run(
                    () =>
                    {
                        if (engines.Find(item.EngineId) is { } engine)
                        {
                            limits.Record(engine, 0, answer.Usage);
                        }
                    },
                    cancellation);
            }
        }));
    }
}
