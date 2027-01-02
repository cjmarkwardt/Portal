namespace Markwardt.Portal.Dev;

/// <summary>Does what is due at a time: resuming, loops, missions, merges, lock expiry, invites and backups.</summary>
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
    private readonly TimeSpan upgradeEvery = TimeSpan.FromMinutes(1);

    // What notices of waits were told by, which stays so that they are also taken back after an update.
    private readonly Dictionary<DefaultUse, string> waits = new()
    {
        [DefaultUse.Merges] = "Merge",
        [DefaultUse.Releases] = "Release",
        [DefaultUse.TitlesAndLabels] = "Titles",
    };

    private readonly string usualWait = "default";
    private readonly IStore store;
    private readonly IEngines engines;
    private readonly IAgents agents;
    private readonly IRemovals removals;
    private readonly IChangeMachine machine;
    private readonly ICycles cycles;
    private readonly ISideChats chats;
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
    private readonly IVisits visits;
    private readonly IPostLimits postLimits;
    private readonly IUploadLimits uploadLimits;
    private readonly IAttachments attachments;
    private readonly ICompactor compactor;
    private readonly IMaintenance maintenance;
    private readonly ILegacyUpgrade upgrade;
    private readonly TimeProvider time;
    private readonly ILogger<Scheduler> logger;
    private readonly DateTimeOffset started;
    private DateTimeOffset invitesAt;
    private DateTimeOffset usageAt;
    private DateTimeOffset upgradeAt;
    private DateTimeOffset tidyAt;
    private Task tidying = Task.CompletedTask;
    private Task backing = Task.CompletedTask;
    private bool isResting;
    private Task reading = Task.CompletedTask;

    /// <summary>Creates it.</summary>
    /// <param name="store">The state.</param>
    /// <param name="machine">The change states.</param>
    /// <param name="cycles">The missions.</param>
    /// <param name="chats">The side chats.</param>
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
    /// <param name="visits">Forgets old addresses and bans.</param>
    /// <param name="postLimits">Forgets old reports and comments.</param>
    /// <param name="uploadLimits">Forgets old uploads.</param>
    /// <param name="attachments">Deletes files nothing uses.</param>
    /// <param name="compactor">Compacts what is long over.</param>
    /// <param name="maintenance">Says when nothing is to be done.</param>
    /// <param name="upgrade">Deletes what was made before Spaces.</param>
    public Scheduler(IStore store, IChangeMachine machine, ICycles cycles, ISideChats chats, IReleases releases, IAccess access, IEngineLimits limits, IInvites invites, IBackups backups, IPeople people, IWorkerClient worker, IActions actions, TimeProvider time, ILogger<Scheduler> logger, IDependencies dependencies, IPins pins, IEngines engines, IAgents agents, IRemovals removals, IRunnerService runners, IRunnerAsks asks, IRunnerLink link, INotifier notifier, IVisits visits, IPostLimits postLimits, IUploadLimits uploadLimits, IAttachments attachments, ICompactor compactor, IMaintenance maintenance, ILegacyUpgrade upgrade)
    {
        this.store = store;
        this.machine = machine;
        this.cycles = cycles;
        this.chats = chats;
        this.releases = releases;
        this.access = access;
        this.limits = limits;
        this.invites = invites;
        this.backups = backups;
        this.people = people;
        this.worker = worker;
        this.actions = actions;
        this.time = time;
        started = time.GetUtcNow();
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
        this.visits = visits;
        this.postLimits = postLimits;
        this.uploadLimits = uploadLimits;
        this.attachments = attachments;
        this.compactor = compactor;
        this.maintenance = maintenance;
        this.upgrade = upgrade;
    }

    /// <inheritdoc />
    public async Task Tick(CancellationToken cancellation = default)
    {
        if (maintenance.IsSettling)
        {
            return;
        }

        if (maintenance.IsOn)
        {
            isResting = true;
            return;
        }

        DateTimeOffset now = time.GetUtcNow();
        await people.Refresh(cancellation: cancellation);
        if (isResting)
        {
            isResting = false;
            await store.Run(Wake, cancellation);
        }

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

        bool hasOld = false;
        await store.Run(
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
                        foreach (ChangeData change in suite.Changes.Where(change => IsWaiting(change) && IsActive(suite, change)).ToList())
                        {
                            Try(() => machine.UpdateLater(suite, change));
                            Try(() => Resume(suite, change));
                            Try(() => machine.AutoUpdate(suite, change));
                            Try(() => machine.Loop(suite, change));
                            Try(() => Retitle(suite, change));
                        }

                        foreach (ChatData chat in suite.Chats.Where(chat => chat.DueFor is not null).ToList())
                        {
                            Try(() => chats.Proceed(suite, chat));
                        }

                        foreach (ReleaseData release in suite.Releases.Where(releases.IsPending).ToList())
                        {
                            Try(() => releases.Proceed(suite, release));
                        }

                        foreach (ProductData product in suite.Products.Where(product => product.Cycles.Count > 0).ToList())
                        {
                            foreach (CycleData cycle in product.Cycles.ToList())
                            {
                                Try(() => cycles.Tick(suite, product, cycle));
                            }
                        }
                    }

                    Try(() => pins.Fill(suite));
                    Try(() => machine.Unblock(suite));
                    Try(() => machine.PumpMerges(suite));
                    Try(() => TellWaits(suite));
                    Try(() => visits.Expire(suite));
                    Try(() => postLimits.Expire(suite));
                    Try(() => compactor.Compact(suite));
                    Try(() => attachments.Sweep(suite));
                }

                Try(TellOwners);
                Try(uploadLimits.Expire);
                hasOld = store.Global.Suites.Any(entry => entry.IsOld);
            },
            cancellation);
        if (backing.IsCompleted)
        {
            backing = BackUp(cancellation);
        }

        // Not beside a backup, which reads what tidying removes.
        if (now >= tidyAt && tidying.IsCompleted && backing.IsCompleted)
        {
            tidyAt = now + tidyEvery;
            tidying = Tidy(cancellation);
        }

        // What was made before Spaces goes as soon as the update stays, and the worker may take a moment to be reached.
        if (hasOld && now >= upgradeAt && tidying.IsCompleted && backing.IsCompleted)
        {
            upgradeAt = now + upgradeEvery;
            tidying = Upgrade(cancellation);
        }
    }

    /// <inheritdoc />
    public Task Settle()
        => Task.WhenAll(backing, tidying, reading);

    private async Task BackUp(CancellationToken cancellation = default)
    {
        try
        {
            await backups.MakeDue(cancellation);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Backing up failed.");
        }
    }

    // Runners were not listened to during maintenance, so none of them counts as gone for that.
    private void Wake()
    {
        foreach (RunnerData runner in store.Global.Runners.Where(runner => !runner.IsRemoved))
        {
            link.Heard(runner.Id);
        }

        foreach (RunData run in store.Suites.SelectMany(suite => suite.Runs.Where(run => run.Heard is not null && run.State is RunState.Waiting or RunState.Running)))
        {
            run.Heard = time.GetUtcNow();
        }
    }

    private async Task Upgrade(CancellationToken cancellation = default)
    {
        try
        {
            await upgrade.Run(cancellation);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Removing the suites made before Spaces failed.");
        }
    }

    // Has the worker remove what nothing needs.
    private async Task Tidy(CancellationToken cancellation = default)
    {
        try
        {
            await upgrade.Run(cancellation);
            await backups.Expire(cancellation);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Removing what is no longer kept failed.");
        }

        List<TidySuite> found = await store.Run(
            () => store.Suites.Select(suite => new TidySuite
            {
                Suite = suite.Ref,
                Keep = suite.Releases.Peek().Where(release => release.Commit is not null)
                        .GroupBy(release => release.ProductId)
                        .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(release => release.Commit!).Distinct()]),
            })
                .ToList(),
            cancellation);

        foreach (TidySuite request in found)
        {
            try
            {
                await worker.Send(request, cancellation);
            }
            catch (DevException exception)
            {
                logger.LogDebug("The suite {Suite} could not be tidied: {Message}", request.Suite.Id, exception.Message);
            }
        }
    }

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

    // Whether something may be due for a change by itself. Most of them need no look each time.
    private bool IsWaiting(ChangeData change)
        => change.State is not (ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled)
            && (change.State == ChangeState.Paused || change.AutoUpdateMinutes is not null || change.Loop is not null || change.NeedsTitle || change.UpdateAfter is not null);

    private bool IsActive(SuiteState suite, ChangeData change)
        => suite.Products.Find(change.ProductId)?.State == LifeState.Active && suite.Lines.Find(change.LineId)?.State != LifeState.Retired;

    // A local run that no runner took, or whose runner went quiet, will never end by itself.
    private void Lost(SuiteState suite)
    {
        DateTimeOffset now = time.GetUtcNow();
        foreach (RunData run in suite.Runs.Where(run => run.State is RunState.Waiting or RunState.Running).ToList())
        {
            if (run.Delivered is null && run.Time < now - untaken)
            {
                actions.Finish(suite, run, false, "No runner took the run.");
            }
            // Nobody could be heard before this started.
            else if (run.Delivered is not null && run.Heard < now - silent && started < now - silent)
            {
                actions.Finish(suite, run, false, "The runner stopped before the run ended.");
            }
        }
    }

    private void ExpireLocks(SuiteState suite)
    {
        DateTimeOffset now = time.GetUtcNow();
        bool IsExpired(PromptData prompt) => prompt.LockedById is not null && prompt.LockedUntil <= now;
        foreach (PromptData prompt in suite.Changes.Where(change => change.Prepared.Concat(change.Queued).Any(IsExpired)).SelectMany(change => change.Prepared.Concat(change.Queued)).Where(IsExpired))
        {
            prompt.LockedById = null;
        }
    }

    private void Resume(SuiteState suite, ChangeData change)
    {
        if (change.State != ChangeState.Paused || change.Pause is not { } pause
            || (pause.ResumeAt is null && pause.BelowUsage is null && !pause.IsLimit && !pause.IsMaintenance) || dependencies.IsHeld(suite, change)
            || agents.Of(suite, change) is not { } agentId)
        {
            return;
        }

        // A mission's change whose agent is no longer shared waits for a person rather than for room.
        if (pause.UserId is { Length: 0 } && !machine.MayRun(suite, change, ""))
        {
            machine.Unshared(suite, change);
            return;
        }

        AgentUse use = machine.Use(suite, change, pause.UserId);
        if (!agents.HasRoom(suite, agentId, use)
            || (pause.ResumeAt is { } at && at > time.GetUtcNow())
            || (pause.BelowUsage is { } share && !IsBelow(agents.Usage(suite, agentId, use), share)))
        {
            return;
        }

        if (pause.UserId is null || !machine.MayRun(suite, change, pause.UserId))
        {
            pause.ResumeAt = null;
            pause.BelowUsage = null;
            pause.IsLimit = false;
            pause.IsMaintenance = false;
            machine.Note(change, "It no longer resumes by itself: whoever set that may no longer run it.");
            return;
        }

        machine.Resume(suite, change, pause.UserId);
    }

    // Usage is shown as a share of the limit that holds, so this is what the page shows.
    private bool IsBelow(AgentUsage usage, double share)
        => usage.Groups.SelectMany(group => group.Engines)
            .Any(engine => engine.IsAvailable && engine.Windows.All(window => window.Percent < share));

    private void Retitle(SuiteState suite, ChangeData change)
    {
        if (change.NeedsTitle && change.TitleJobId is null && change.State is not (ChangeState.Report or ChangeState.Merging or ChangeState.Merged or ChangeState.Released or ChangeState.Cancelled))
        {
            machine.Title(suite, change);
        }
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
            Waits(suite, DefaultUse.Merges, suite.Products.Find(change.ProductId), waiting);
        }

        // Reading and recording on the line wait for the worker rather than for an agent.
        foreach (ReleaseData release in suite.Releases.Where(releases.IsPending).ToList())
        {
            bool isScript = releases.IsUnderway(release) ? release.Stage is ReleaseStage.Checking or ReleaseStage.Building : release.Deploy == DeployState.Waiting;
            if (isScript || (releases.IsUnderway(release) ? release.Stage is ReleaseStage.Summarizing or ReleaseStage.Fixing : release.Deploy == DeployState.Fixing))
            {
                Waits(suite, DefaultUse.Releases, suite.Products.Find(release.ProductId), waiting, isScript);
            }
        }

        foreach (ChangeData change in suite.Changes.Where(change => change.NeedsTitle && change.TitleJobId is null && change.State == ChangeState.Open).ToList())
        {
            Waits(suite, DefaultUse.TitlesAndLabels, suite.Products.Find(change.ProductId), waiting);
        }

        foreach (ChangeData change in suite.Changes.Where(change => change.State == ChangeState.Paused && change.Pause is { IsLimit: true } && IsActive(suite, change)).ToList())
        {
            ProductData product = suite.Products.Find(change.ProductId)!;
            string? usual = agents.Default(suite, product);
            if ((change.AgentId is null || change.AgentId == usual) && (usual is null || !agents.IsAvailable(suite, usual, new() { Product = product })))
            {
                waiting.Add(usualWait);
            }
        }

        foreach (string key in suite.Data.Notified.Except(waiting))
        {
            notifier.Withdraw($"agents:{suite.Id}:{key}");
        }

        suite.Data.Notified.IntersectWith(waiting);
        foreach (string key in waiting.Where(key => !suite.Data.Notified.Contains(key)))
        {
            List<string> hosts = [.. suite.Data.Members.Keys.Where(userId => access.Actual(() => access.Has(suite.Data, userId, PermissionKeys.ManageAgents)))];
            string what = key switch
            {
                "Merge" => "A merge waits for an agent",
                "Release" => "A release waits for an agent",
                "Titles" => "Titles and labels wait for an agent",
                _ => "Work waits for the default agent",
            };
            notifier.Tell(suite, new() { Kind = NoticeKinds.Needs, Thing = $"agents:{suite.Id}:{key}", Title = suite.Data.Name, Text = what, Path = $"_/suites/{suite.Id}?tab=agents" }, hosts);
            suite.Data.Notified.Add(key);
        }
    }

    private void Waits(SuiteState suite, DefaultUse kind, ProductData? product, HashSet<string> waiting, bool isScript = false)
    {
        AgentUse use = new() { Product = product, IsScript = isScript };
        if (!agents.For(suite, kind, product).SelectMany(group => group).Any(agentId => agents.IsAvailable(suite, agentId, use)))
        {
            waiting.Add(waits[kind]);
        }
    }

    // An owner is told once of each thing an engine lacks.
    private void TellOwners()
    {
        foreach (EngineData engine in store.Global.Engines.Where(engine => engine.IsUnready != engine.IsOwnerTold || (engine.IsUnready && engine.NeedsUpdate != engine.IsOwnerToldOfUpdate)).ToList())
        {
            string lack = engine.NeedsUpdate ? $"The text engine needs {engine.Provider} installed or updated"
                : engine.HasKey ? $"The text engine lacks its {(engine.Provider == ProviderKind.Copilot ? "GitHub token" : "API key")}"
                : "The text engine is logged out";
            TellOwner(engine.Id, engine.OwnerId!, engine.Name, lack, engine.IsUnready, engine.IsOwnerTold && (!engine.IsUnready || engine.NeedsUpdate == engine.IsOwnerToldOfUpdate));
            engine.IsOwnerToldOfUpdate = engine.NeedsUpdate;
            engine.IsOwnerTold = engine.IsUnready;
        }

        foreach (ImageEngineData engine in store.Global.ImageEngines.Where(engine => (engine.IsUnready || engine.LacksModels) != engine.IsOwnerTold).ToList())
        {
            bool isUnready = engine.IsUnready || engine.LacksModels;
            TellOwner(engine.Id, engine.OwnerId, engine.Name, engine.LacksModels ? "The image engine needs its models picked" : "The image engine lacks its API key", isUnready, engine.IsOwnerTold);
            engine.IsOwnerTold = isUnready;
        }

        foreach (ImageEngineData engine in store.Global.ImageEngines.Where(engine => engine.GoneModels.Count > 0).ToList())
        {
            string text = $"OpenAI no longer offers {string.Join(" and ", engine.GoneModels)}, so its newest model is used";
            notifier.Tell(null, new() { Kind = NoticeKinds.Needs, Thing = $"engine:{engine.Id}:models", Title = engine.Name, Text = text, Path = "_/runners" }, [engine.OwnerId]);
            engine.GoneModels = [];
        }
    }

    private void TellOwner(string engineId, string ownerId, string name, string text, bool isUnready, bool isTold)
    {
        if (isUnready && !isTold)
        {
            notifier.Tell(null, new() { Kind = NoticeKinds.Needs, Thing = $"engine:{engineId}", Title = name, Text = text, Path = "_/runners" }, [ownerId]);
        }
        else if (!isUnready && isTold)
        {
            notifier.Withdraw($"engine:{engineId}");
        }
    }

    // What the missions that have nothing available for their planner could run on.
    private IEnumerable<AgentLeaf> Planners(SuiteState suite)
        => suite.Products.SelectMany(product => product.Cycles.Where(cycle => cycles.IsActive(suite, product, cycle)).Select(cycle => (product, cycle)))
            .Select(item => (Use: new AgentUse { Product = item.product }, AgentIds: cycles.AgentsOf(suite, item.product, item.cycle).SelectMany(group => group).ToList()))
            .Where(item => !item.AgentIds.Any(agentId => agents.IsAvailable(suite, agentId, item.Use)))
            .SelectMany(item => item.AgentIds)
            .SelectMany(agentId => agents.Leaves(suite, agentId).SelectMany(group => group));

    // What a paused change or a mission's planner waits on is asked of its runner, since nothing else runs to report it.
    private async Task ReadUsage(CancellationToken cancellation = default)
    {
        List<(string EngineId, string RunnerId, RunnerQuery Query)> ask = await store.Run(
            () => store.Suites.SelectMany(suite => suite.Changes
                    .Where(change => change.State == ChangeState.Paused && change.Pause is { } pause && (pause.IsLimit || pause.BelowUsage is not null))
                    .SelectMany(change => agents.Of(suite, change) is { } agentId ? agents.Leaves(suite, agentId).SelectMany(group => group) : [])
                    .Concat(Planners(suite)))
                .Select(leaf => leaf.Engine)
                .Where(engine => !engine.HasKey && !engine.IsUnready && engine.Provider != ProviderKind.Local && link.IsOnline(engine.ComputerId!))
                .DistinctBy(engine => engine.Id)
                .Select(engine => (engine.Id, engine.ComputerId!, new RunnerQuery
                {
                    Id = Ids.New(),
                    Kind = RunnerQueryKind.Usage,
                    Place = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "The runner",
                    Provider = engine.Provider,
                    EngineId = engine.Id,
                    SignInId = engine.SignInId,
                    Address = engine.Address,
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
                            limits.Record(engine, 0, answer.Usage, isWhole: true);
                        }
                    },
                    cancellation);
            }
        }));
    }
}
