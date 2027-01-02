namespace Markwardt.Portal.Dev;

/// <summary>
/// What runners ask of Dev. A runner is either a registration, or the holder of one local run's ticket; each may only
/// fetch what its user may see and send back the results of its own work.
/// </summary>
internal interface IRunnerService
{
    /// <summary>Registers a runner with a code.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<PairResult> Pair(PairRunner request, CancellationToken cancellation = default);

    /// <summary>Who a token stands for, if its user still has an account.</summary>
    /// <param name="token">A registration's token or a run's ticket.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The runner as the other methods take it, or null.</returns>
    Task<string?> Authenticate(string token, CancellationToken cancellation = default);

    /// <summary>Waits for something for a registered runner to do, without costing anything until there is.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <param name="appUrl">Dev's address.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<RunnerJobs> Poll(string runnerId, string appUrl, PollJobs request, CancellationToken cancellation = default);

    /// <summary>Takes a local run to carry out.</summary>
    /// <param name="runner">The holder of the run's ticket.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The run.</returns>
    Task<RunnerJob> Claim(string runner, ClaimRun request, CancellationToken cancellation = default);

    /// <summary>The files a job works on.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<SourceManifest> Manifest(string runner, string jobId, CancellationToken cancellation = default);

    /// <summary>Says which commits of a product a job may fetch.</summary>
    /// <param name="runner">Who asks.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="productId">The product.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>What git is to serve.</returns>
    Task<GitView> Fetching(string runner, string jobId, string productId, CancellationToken cancellation = default);

    /// <summary>Gets a large file that a state of a job names.</summary>
    /// <param name="runner">Who asks.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="productId">The product.</param>
    /// <param name="id">The content's checksum.</param>
    /// <param name="offset">Where to start.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The content from there and the size of all of it.</returns>
    Task<(Stream Content, long Size)> Large(string runner, string jobId, string productId, string id, long offset, CancellationToken cancellation = default);

    /// <summary>Opens a file attached to what a job was asked, or a release file it is given.</summary>
    /// <param name="runner">Who asks.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="id">The file.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The path, or null when the job has no such file.</returns>
    Task<string?> Attachment(string runner, string jobId, string id, CancellationToken cancellation = default);

    /// <summary>Finds where what a job pushes is kept until it is whole, once the job may push.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The folder, which is the same for every job of the suite, so that another goes on with what one began.</returns>
    Task<string> Incoming(string runner, string jobId, CancellationToken cancellation = default);

    /// <summary>Takes in a pushed state.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="pack">The file with its pack.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The large files still wanted.</returns>
    Task<PushReceived> Push(string runner, string jobId, string commit, string pack, CancellationToken cancellation = default);

    /// <summary>Notes what was pushed, also when the answer to a push is given again.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="received">What came of it.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Pushed(string runner, string jobId, string commit, PushReceived received, CancellationToken cancellation = default);

    /// <summary>Says whether a large file was asked for after a push.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="id">The content's checksum.</param>
    /// <param name="size">Its size.</param>
    /// <returns>Whether it is to be sent.</returns>
    bool IsWanted(string jobId, string id, long size);

    /// <summary>Takes in a large file.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="content">The content.</param>
    /// <param name="file">The file with it.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Keep(string runner, string jobId, LfsFile content, string file, CancellationToken cancellation = default);

    /// <summary>Takes what releases have already of the files a script handed back.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="request">The files.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>Those to upload.</returns>
    Task<FilesWanted> Offer(string runner, OfferFiles request, CancellationToken cancellation = default);

    /// <summary>Shows a runner that this is the Dev that knows its token.</summary>
    /// <param name="request">Whose token, and what to prove it over.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The proof.</returns>
    Task<ServerProof> Prove(ProveServer request, CancellationToken cancellation = default);

    /// <summary>Removes what a suite's jobs that are gone left on the server.</summary>
    /// <param name="suite">The suite.</param>
    void Sweep(SuiteState suite);

    /// <summary>Takes in a file a script handed back.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="name">The name.</param>
    /// <param name="content">The contents.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Upload(string runner, string jobId, string name, Stream content, CancellationToken cancellation = default);

    /// <summary>Finds where the parts of a file of a job are kept while it is sent.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="name">The file's name or path.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The folder.</returns>
    Task<string> PartFolder(string runner, string jobId, string name, CancellationToken cancellation = default);

    /// <summary>Takes in what a job says while it runs.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Report(string runner, ReportJob request, CancellationToken cancellation = default);

    /// <summary>Takes the answer to a question, counting what it used where nobody waits for it any more.</summary>
    /// <param name="runner">Who answers.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once it is taken.</returns>
    Task Answered(string runner, ReportAnswer answer, CancellationToken cancellation = default);

    /// <summary>Ends a job.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Finish(string runner, FinishJob request, CancellationToken cancellation = default);

    /// <summary>Reads or writes the journals of what a job works on, for its AI.</summary>
    /// <param name="runner">The runner doing the job.</param>
    /// <param name="request">The request, which sent again is not done twice.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>What the AI is told, a refusal included.</returns>
    Task<JournalAnswer> Journal(string runner, UseJournal request, CancellationToken cancellation = default);

    /// <summary>Cuts off the work whose runner has gone quiet, or whose engine can no longer take it.</summary>
    /// <param name="suite">The suite.</param>
    /// <remarks>Only within <see cref="IStore.Run{T}" />.</remarks>
    void Lose(SuiteState suite);

    /// <summary>Unregisters a runner: its engines leave every suite and what it was doing is cut off.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <remarks>Only within <see cref="IStore.Run{T}" />.</remarks>
    void Remove(string runnerId);
}

/// <inheritdoc />
internal sealed class RunnerService : IRunnerService
{
    private readonly TimeSpan pollWait = TimeSpan.FromSeconds(50);
    private readonly TimeSpan lostAfter = TimeSpan.FromMinutes(1);
    private readonly TimeSpan silentAfter = TimeSpan.FromMinutes(5);
    private readonly TimeSpan savedEvery = TimeSpan.FromMinutes(10);
    private readonly TimeSpan runHeardEvery = TimeSpan.FromSeconds(30);
    private readonly TimeSpan incomingKept = TimeSpan.FromDays(2);

    // What a job may put into the thread about its helpers.
    private readonly int mostHanded = 100;
    private readonly int longestTask = 8000;
    private readonly int longestProblem = 300;
    private readonly string ticketStart = "run.";
    private readonly string runStart = "run:";
    private readonly ConcurrentDictionary<string, Staged> staged = new();

    // The large files asked for after each job's pushes.
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, long>> wanted = new();
    private readonly IStore store;
    private readonly IPortal portal;
    private readonly IPairing pairing;
    private readonly IRunnerDownloads downloads;
    private readonly IPeople people;
    private readonly IAccess access;
    private readonly IBriefs briefs;
    private readonly IJobs jobs;
    private readonly ISideChats chats;
    private readonly IActions actions;
    private readonly IChangeMachine machine;
    private readonly IReleases releases;
    private readonly IReleaseScripts scripts;
    private readonly IEngineLimits limits;
    private readonly IEngines engines;
    private readonly IRemovals removals;
    private readonly ILineRules lines;
    private readonly IWorkerClient worker;
    private readonly IRunnerAsks asks;
    private readonly IRunnerLink link;
    private readonly TimeProvider time;
    private readonly IFreeUpdates updates;
    private readonly IMaintenance maintenance;
    private readonly IJournals journals;
    private readonly ICycles cycles;

    private readonly IImageExchanges images;

    /// <summary>Creates it.</summary>
    /// <param name="store">The state.</param>
    /// <param name="pairing">The registration codes.</param>
    /// <param name="downloads">The runner packages.</param>
    /// <param name="people">The users.</param>
    /// <param name="access">The permissions.</param>
    /// <param name="briefs">What the AI is given.</param>
    /// <param name="jobs">The jobs.</param>
    /// <param name="chats">The side chats.</param>
    /// <param name="actions">The runs.</param>
    /// <param name="machine">The change states.</param>
    /// <param name="releases">The releases.</param>
    /// <param name="scripts">What the scripts of releases are given.</param>
    /// <param name="limits">The engine limits.</param>
    /// <param name="engines">The engines.</param>
    /// <param name="removals">Removes engines.</param>
    /// <param name="lines">The line rules.</param>
    /// <param name="worker">The worker.</param>
    /// <param name="asks">What runners are asked.</param>
    /// <param name="link">Which runners are connected.</param>
    /// <param name="time">The clock.</param>
    /// <param name="updates">The updates that need no AI.</param>
    /// <param name="portal">Says when the module stops.</param>
    /// <param name="maintenance">Says when no work is given out.</param>
    /// <param name="journals">The journals.</param>
    /// <param name="cycles">The missions, whose planners it runs.</param>
    /// <param name="images">The images under way.</param>
    public RunnerService(IStore store, IPairing pairing, IRunnerDownloads downloads, IPeople people, IAccess access, IBriefs briefs, IJobs jobs, ISideChats chats, IActions actions, IChangeMachine machine, IReleases releases, IReleaseScripts scripts, IEngineLimits limits, IEngines engines, IRemovals removals, ILineRules lines, IWorkerClient worker, IRunnerAsks asks, IRunnerLink link, TimeProvider time, IFreeUpdates updates, [FromKeyedServices(DevModule.Key)] IPortal portal, IMaintenance maintenance, IJournals journals, ICycles cycles, IImageExchanges images)
    {
        this.store = store;
        this.portal = portal;
        this.maintenance = maintenance;
        this.journals = journals;
        this.cycles = cycles;
        this.images = images;
        this.pairing = pairing;
        this.downloads = downloads;
        this.people = people;
        this.access = access;
        this.briefs = briefs;
        this.jobs = jobs;
        this.chats = chats;
        this.actions = actions;
        this.machine = machine;
        this.releases = releases;
        this.scripts = scripts;
        this.limits = limits;
        this.engines = engines;
        this.removals = removals;
        this.lines = lines;
        this.worker = worker;
        this.asks = asks;
        this.link = link;
        this.time = time;
        this.updates = updates;
    }

    /// <inheritdoc />
    public async Task<PairResult> Pair(PairRunner request, CancellationToken cancellation = default)
    {
        string name = request.ComputerName.Trim();
        if (name.Length is 0 or > 80 || request.MachineId.Length is 0 or > 100)
        {
            throw new DevException("That computer is not described.");
        }

        if (request.Platform != "linux")
        {
            throw new DevException("Only a Linux computer is registered. Elsewhere the runner runs actions without it.");
        }

        string userId = pairing.Redeem(request.Code) ?? throw new DevException("The code is not right or has expired. Try again from Dev.", 403);
        string token = Ids.Secret();
        string id = await store.Run(
            () =>
            {
                // A name of the account's own choosing outlasts the registration.
                string called = store.Global.RunnerNames.Find(RunnerNameData.Key(userId, request.MachineId))?.Name ?? name;

                // Registering again, such as after the runner lost its files, keeps the engines of the registration.
                if (store.Global.Runners.FirstOrDefault(runner => runner.UserId == userId && runner.MachineId == request.MachineId && !runner.IsRemoved) is { } known)
                {
                    known.TokenHash = Ids.Hash(token);
                    known.Name = called;
                    known.IsIsolationReady = request.IsIsolationReady;
                    known.IsolationProblem = request.IsolationProblem;
                    return known.Id;
                }

                RunnerData added = new() { Id = Ids.New(), UserId = userId, MachineId = request.MachineId, Name = called, Platform = request.Platform, TokenHash = Ids.Hash(token), LastSeen = time.GetUtcNow(), IsIsolationReady = request.IsIsolationReady, IsolationProblem = request.IsolationProblem };
                store.Global.Runners.Add(added);
                return added.Id;
            },
            cancellation);
        link.Heard(id);
        return new() { Token = token, ComputerId = id };
    }

    /// <inheritdoc />
    public async Task<string?> Authenticate(string token, CancellationToken cancellation = default)
    {
        if (token.Length == 0)
        {
            return null;
        }

        await people.Refresh(null, cancellation);
        string hash = Ids.Hash(token);
        if (token.StartsWith(ticketStart, StringComparison.Ordinal))
        {
            string[] parts = token.Split('.');
            return parts.Length != 4 ? null : await store.Run(
                () =>
                {
                    if (store.Suite(parts[1]) is not { } suite || suite.Runs.Find(parts[2]) is not { State: RunState.Waiting or RunState.Running } run || run.TicketHash != hash || people.Find(run.UserId) is null)
                    {
                        return null;
                    }

                    // Anything it asks for shows it is still there: fetching the files of a large product says nothing else.
                    if (run.Delivered is not null && (run.Heard is not { } heard || heard < time.GetUtcNow() - runHeardEvery))
                    {
                        run.Heard = time.GetUtcNow();
                    }

                    return $"{runStart}{suite.Id}:{run.Id}";
                },
                cancellation);
        }

        // One that was unregistered is still let in to be told so, its account deleted or not.
        string? known = await store.Run(
            () => store.Global.Runners.FirstOrDefault(runner => runner.TokenHash == hash) is { } found && (found.IsRemoved || people.Find(found.UserId) is not null) ? found.Id : null,
            cancellation);

        // Anything it asks for shows it is there, also while its next poll has yet to come through.
        if (known is not null)
        {
            link.Heard(known);
        }

        return known;
    }

    /// <inheritdoc />
    public async Task<RunnerJobs> Poll(string runnerId, string appUrl, PollJobs request, CancellationToken cancellation = default)
    {
        int engineCount = 0;
        IReadOnlyList<RunnerAccount> accounts = [];
        RunnerJobs Answer(IReadOnlyList<RunnerJob> found, IReadOnlyList<RunnerQuery> asked, bool isUnregistered)
        {
            string latest = downloads.Version("linux");
            return new()
            {
                Jobs = found,
                Queries = asked,
                Version = latest.Length > 0 ? latest : request.Version,
                DownloadUrl = $"{appUrl.TrimEnd('/')}/{DevRoutes.RunnerDownload}linux",
                IsUnregistered = isUnregistered,
                Engines = engineCount,
                Accounts = accounts,
            };
        }

        bool isThere = await store.Run(
            () =>
            {
                RunnerData runner = Registration(runnerId);
                if (runner.IsRemoved)
                {
                    // Once told, there is nothing left of it.
                    store.Global.Runners.Remove(runnerId);
                    return false;
                }

                if (maintenance.IsOn)
                {
                    return true;
                }

                runner.IsIsolationReady = request.IsIsolationReady;
                runner.IsolationProblem = request.IsolationProblem;
                if (request.MachineId.Length is > 0 and <= 100)
                {
                    runner.MachineId = request.MachineId;
                }

                if (request.Unready is { } unready)
                {
                    foreach (EngineData engine in store.Global.Engines.Where(engine => engine.ComputerId == runnerId))
                    {
                        engine.IsUnready = unready.Contains(engine.Id);
                        engine.NeedsUpdate = request.Outdated.Contains(engine.Id);
                        engine.StartsServer = request.Startable.Contains(engine.Id);
                    }

                    foreach (ImageEngineData engine in store.Global.ImageEngines.Where(engine => engine.ComputerId == runnerId))
                    {
                        engine.IsUnready = unready.Contains(engine.Id);
                    }
                }

                if (runner.LastSeen is not { } seen || seen < time.GetUtcNow() - savedEvery)
                {
                    runner.LastSeen = time.GetUtcNow();
                }

                FailLost(runner, [.. request.ActiveJobIds]);
                StopUnknown(runner, request.ActiveJobIds);
                return true;
            },
            cancellation);
        if (!isThere)
        {
            return Answer([], [], true);
        }

        // One of another version would not understand what is new in this one, and is given no work until it has this one.
        bool isCurrent = downloads.Version("linux") is var current && (current.Length == 0 || request.Version == current);
        using IDisposable polling = link.Polling(runnerId);
        DateTimeOffset until = time.GetUtcNow() + pollWait;
        while (true)
        {
            // Asked before looking, so that what is queued meanwhile wakes this.
            Task signalled = link.Signalled(runnerId);
            (List<RunnerJob> found, bool isRemoved, engineCount, accounts) = await store.Run(
                () => store.Global.Runners.Find(runnerId) is { IsRemoved: false } runner
                    ? (Deliver(runner, isCurrent), false, store.Global.Engines.Count(engine => engine.ComputerId == runnerId), Accounts(runnerId, isCurrent))
                    : (new List<RunnerJob>(), true, 0, []),
                cancellation);
            IReadOnlyList<RunnerQuery> asked = asks.Take(runnerId, isCurrent);
            TimeSpan left = until - time.GetUtcNow();

            // A removed runner is told so by its next poll, and one whose engines are gone or new at once, for the machine they run in.
            if (found.Count > 0 || asked.Count > 0 || isRemoved || left <= TimeSpan.Zero || (request.Engines is { } known && known != engineCount))
            {
                return Answer(found, asked, false);
            }

            // A held request ends when the module stops, which the portal does not wait long for.
            using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancellation, portal.Stopping);
            await Task.WhenAny(signalled, Task.Delay(left, time, ending.Token));
            cancellation.ThrowIfCancellationRequested();
            if (portal.Stopping.IsCancellationRequested)
            {
                return Answer(found, asked, false);
            }
        }
    }

    /// <inheritdoc />
    public Task<RunnerJob> Claim(string runner, ClaimRun request, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                (SuiteState suite, RunData run) = Ticketed(runner, request.RunId) ?? throw DevException.Missing("The run");
                if (run.Delivered is not null)
                {
                    throw new DevException("It is already being run.");
                }

                ProductData product = suite.Products.Find(run.ProductId)!;
                if (!actions.MayRun(suite, product, run.UserId) || !SeesSources(suite, run.UserId, suite.Lines.Find(run.LineId)!)
                    || (run.ChangeId is not null && !access.Has(suite.Data, run.UserId, PermissionKeys.Report, product)))
                {
                    actions.Finish(suite, run, false, "You may no longer run it.");
                    throw DevException.Forbidden("You may no longer run it.");
                }

                run.Delivered = run.Heard = time.GetUtcNow();
                return actions.ForRunner(suite, run);
            },
            cancellation);

    /// <inheritdoc />
    public async Task<SourceManifest> Manifest(string runner, string jobId, CancellationToken cancellation = default)
    {
        (SuiteRef suite, List<TreeSource> sources, PinChange? pin, PrepareUpdate? update, ApplyWork? unapplied) = await store.Run(() => Sources(runner, jobId), cancellation);

        // The work is taken in on the commit the change starts from, so those are the files it is done on.
        if (pin is not null)
        {
            await updates.Settle(pin.ChangeId, cancellation);
            await worker.Send(pin, cancellation);
        }

        // What a turn that was cut off sent back is taken in first, so that it goes on from there.
        if (unapplied is not null)
        {
            await TakeIn(unapplied, cancellation);
        }

        // An update or a merge is worked on from the merge of the line into the change, conflicts and all.
        string? prompt = null;
        if (update is not null)
        {
            PreparedUpdate prepared = await worker.Send(update, cancellation);
            sources[0] = sources[0] with { Tree = new() { ProductId = update.Product.ProductId, Commit = prepared.Commit } };
            prompt = prepared.Prompt;
        }

        List<SourceState> states = [.. (await worker.Send(new FindSources { Suite = suite, Sources = sources }, cancellation)).Sources];
        return await store.Run(
            () =>
            {
                // Kept with the job, so that it goes on fetching and pushing after Dev started again.
                if (Work(runner, jobId) is { } work)
                {
                    work.Job.Sources = states;
                    work.Job.Received = null;

                    // Only now is it known how old the files are.
                    if (work.Job.Kind.ReadsOnly && work.Job.FilesTime is { } made)
                    {
                        prompt = $"{work.Job.Prompt}\n\nThe files are as they were at {made.UtcDateTime:yyyy-MM-dd HH:mm} UTC.";
                    }
                }
                else if (Ticketed(runner, jobId) is { } ticketed)
                {
                    ticketed.Run.Sources = states;
                }

                return new SourceManifest { Sources = states, Attachments = Attached(runner, jobId), Prompt = prompt };
            },
            cancellation);
    }

    /// <inheritdoc />
    public async Task<GitView> Fetching(string runner, string jobId, string productId, CancellationToken cancellation = default)
    {
        (SuiteRef suite, List<string> commits) = await Given(runner, jobId, productId, cancellation);
        return new() { Suite = suite, ProductId = productId, Head = "state-0", Refs = [.. commits.Select((commit, index) => new GitRef { Name = $"refs/heads/state-{index}", Commit = commit })] };
    }

    /// <inheritdoc />
    public async Task<(Stream Content, long Size)> Large(string runner, string jobId, string productId, string id, long offset, CancellationToken cancellation = default)
    {
        (SuiteRef suite, List<string> commits) = await Given(runner, jobId, productId, cancellation);
        LfsFound found = await worker.Send(new FindLfs { Suite = suite, ProductId = productId, Ids = [id], NamedBy = commits }, cancellation);
        if (!found.Sizes.TryGetValue(id, out long size) || offset < 0 || offset > size)
        {
            throw DevException.Missing("The file");
        }

        return (await worker.Read(new ReadSource { Suite = suite, ProductId = productId, Object = id, IsLfs = true, Offset = offset }, cancellation), size);
    }

    /// <inheritdoc />
    public Task<string> Incoming(string runner, string jobId, CancellationToken cancellation = default)
        => store.Run(() => Path.Combine(Pushing(runner, jobId).Suite.Location, "incoming", runner), cancellation);

    /// <inheritdoc />
    public async Task<PushReceived> Push(string runner, string jobId, string commit, string pack, CancellationToken cancellation = default)
    {
        TakePush request = await store.Run(
            () =>
            {
                (SuiteState suite, JobData job) = Pushing(runner, jobId);
                return new TakePush
                {
                    Suite = suite.Ref,
                    ProductId = suite.Changes.Find(job.ChangeId)?.ProductId ?? suite.Releases.Find(job.ReleaseId)!.ProductId,
                    ChangeId = job.ChangeId.Length > 0 ? job.ChangeId : $"fix-{job.ReleaseId}",
                    Base = job.Sources.FirstOrDefault()?.Commit,
                    Commit = commit,
                    Pack = pack,
                };
            },
            cancellation);
        return await worker.Send(request, cancellation);
    }

    /// <inheritdoc />
    public async Task Pushed(string runner, string jobId, string commit, PushReceived received, CancellationToken cancellation = default)
    {
        await store.Run(() => Pushing(runner, jobId).Job.Received = commit, cancellation);
        foreach (LfsFile file in received.Wanted)
        {
            wanted.GetOrAdd(jobId, _ => new())[file.Id] = file.Size;
        }
    }

    /// <inheritdoc />
    public bool IsWanted(string jobId, string id, long size)
        => wanted.TryGetValue(jobId, out ConcurrentDictionary<string, long>? files) && files.TryGetValue(id, out long expected) && expected == size;

    /// <inheritdoc />
    public async Task Keep(string runner, string jobId, LfsFile content, string file, CancellationToken cancellation = default)
    {
        KeepLfs request = await store.Run(
            () =>
            {
                (SuiteState suite, JobData job) = Pushing(runner, jobId);
                return new KeepLfs { Suite = suite.Ref, ProductId = suite.Changes.Find(job.ChangeId)?.ProductId ?? suite.Releases.Find(job.ReleaseId)!.ProductId, Content = content, File = file };
            },
            cancellation);
        await worker.Send(request, cancellation);
    }

    /// <inheritdoc />
    public async Task<FilesWanted> Offer(string runner, OfferFiles request, CancellationToken cancellation = default)
    {
        List<(HandedFile File, string? Path)> offered = await store.Run(
            () =>
            {
                (SuiteState suite, JobData job) = Work(runner, request.JobId) ?? throw DevException.Missing("The job");
                ILookup<string, string> had = job.Kind != JobKind.Script ? throw DevException.Missing("The job")
                    : suite.Releases.SelectMany(release => release.Files.Select(file => (Key: $"{file.Sha256} {file.Size}", Path: Path.Combine(scripts.Folder(suite, release.Id), file.Name)))).ToLookup(item => item.Key, item => item.Path);
                return request.Files.Select(file => (file, had[$"{file.Sha256} {file.Size}"].FirstOrDefault(File.Exists))).ToList();
            },
            cancellation);
        List<string> lacking = [];
        foreach ((HandedFile file, string? path) in offered)
        {
            Staged stage = staged[request.JobId] = await Staging(runner, request.JobId, file.Name, cancellation);
            string target = Path.Combine(stage.Folder, "work", file.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (path is null || !Paths.Link(path, target))
            {
                lacking.Add(file.Name);
                continue;
            }

            stage.Known[file.Name] = new() { Name = file.Name, Size = file.Size, Sha256 = file.Sha256 };
        }

        return new() { Names = lacking };
    }

    /// <inheritdoc />
    public Task<ServerProof> Prove(ProveServer request, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                string[] parts = request.Id.Split('.');
                string? key = parts is ["run", string suiteId, string runId]
                    ? store.Suite(suiteId)?.Runs.Find(runId) is { State: RunState.Waiting or RunState.Running } run ? run.TicketHash : null
                    : store.Global.Runners.Find(request.Id)?.TokenHash;
                return key is null || request.Nonce.Length is 0 or > 100
                    ? throw DevException.Missing("The token")
                    : new ServerProof { Proof = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(request.Nonce))) };
            },
            cancellation);

    /// <inheritdoc />
    public async Task Upload(string runner, string jobId, string name, Stream content, CancellationToken cancellation = default)
    {
        string target = Path.Combine((await Staging(runner, jobId, name, cancellation)).Folder, "work", name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using FileStream file = File.Create(target);
        await content.CopyToAsync(file, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> PartFolder(string runner, string jobId, string name, CancellationToken cancellation = default)
        => Path.Combine((await Staging(runner, jobId, name, cancellation)).Folder, "parts");

    /// <inheritdoc />
    public Task Report(string runner, ReportJob request, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                if (Work(runner, request.JobId) is { } work)
                {
                    Said(work.Suite, work.Job, request);
                    if (engines.Find(work.Job.EngineId) is { } engine && (request.Tokens > 0 || request.Windows.Count > 0))
                    {
                        limits.Came(engine, work.Job.Model, request.Model);
                        limits.Record(engine, Math.Max(0, request.Tokens), request.Windows);
                        HoldToLimit(engine);
                    }

                    Used(work.Job, request.HelperUses).ForEach(HoldToLimit);
                }
                else if (Ticketed(runner, request.JobId) is { Run.Delivered: not null } ticketed)
                {
                    ticketed.Run.Heard = time.GetUtcNow();
                    if (!string.IsNullOrWhiteSpace(request.Activity))
                    {
                        ticketed.Run.State = RunState.Running;

                        // A step taken counts as a sign of life; how far a download is does too.
                        if (ticketed.Run.Activity != request.Activity)
                        {
                            ticketed.Run.PrintedAt = time.GetUtcNow();
                        }

                        ticketed.Run.Activity = request.Activity;
                        ticketed.Run.Progress = request.Progress is { } progress ? Math.Clamp(progress, 0, 100) : null;
                    }

                    if (request.Output is not null)
                    {
                        ticketed.Run.State = RunState.Running;
                        actions.Print(ticketed.Run, request.Output);
                    }
                }
            },
            cancellation);

    /// <inheritdoc />
    public async Task<JournalAnswer> Journal(string runner, UseJournal request, CancellationToken cancellation = default)
    {
        try
        {
            return await store.Run(
                () =>
                {
                    (SuiteState suite, JobData job) = Work(runner, request.JobId) ?? throw DevException.Missing("The job");
                    ChangeData? change = suite.Changes.Find(job.ChangeId);
                    LineData line = (change is null ? suite.Lines.Find(suite.Releases.Find(job.ReleaseId)?.LineId ?? job.LineId) : briefs.LineOf(suite, change)) ?? throw DevException.Missing("The line");
                    return new JournalAnswer { Text = journals.Use(suite, line, change, journals.For(job.Kind), request.Call) };
                },
                cancellation);
        }
        catch (DevException refused) when (!refused.IsPassing)
        {
            return new() { Problem = refused.Message };
        }
    }

    /// <inheritdoc />
    public async Task Answered(string runner, ReportAnswer answer, CancellationToken cancellation = default)
    {
        if (asks.Answer(runner, answer) is { } engineId && (answer.Tokens > 0 || answer.Usage.Count > 0 || answer.Images.Count > 0))
        {
            await store.Run(
                () =>
                {
                    if (engines.Find(engineId) is { } engine)
                    {
                        limits.Record(engine, answer.Tokens, answer.Usage);
                    }
                    else if (engines.FindImages(engineId) is { } made)
                    {
                        limits.Record(made, Math.Min(answer.Images.Count, ImageFiles.MostMade));
                    }
                },
                cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Finish(string runner, FinishJob request, CancellationToken cancellation = default)
    {
        if (await store.Run(() => IsOutdated(runner, request), cancellation))
        {
            return;
        }

        Outcome outcome = await store.Run(() => Result(runner, request), cancellation);
        List<WorkerFile> files = outcome.Stage is null ? [] : await Handed(outcome.Stage, request.Files, cancellation);
        CheckpointResult? applied = null;
        MergeOutcome? merged = null;
        string? problem = null;
        List<string>? binaries = null;
        if (outcome.Apply is { } apply)
        {
            try
            {
                if (outcome.Kind == JobKind.Merge)
                {
                    merged = await worker.Send(new ApplyMerge { Work = apply }, cancellation);
                }
                else
                {
                    applied = outcome.Kind == JobKind.Update ? await worker.Send(new ApplyUpdate { Work = apply }, cancellation) : await worker.Send(apply, cancellation);
                    binaries = outcome.Kind == JobKind.Fix ? null : await Binaries(apply, cancellation);
                }
            }
            // While the worker is away, as after an update, the runner is told so and sends its result again.
            catch (DevException exception) when (!exception.IsPassing)
            {
                problem = $"The work could not be taken in: {exception.Message}";
            }
        }

        await store.Run(() => Conclude(runner, request, applied, merged, problem, binaries, files), cancellation);
        wanted.TryRemove(request.JobId, out _);
        if (staged.TryRemove(request.JobId, out Staged? stage))
        {
            Paths.Delete(stage.Folder);
        }
    }

    /// <inheritdoc />
    public void Lose(SuiteState suite)
    {
        DateTimeOffset before = time.GetUtcNow() - silentAfter;
        foreach (JobData job in suite.Jobs.Where(job => job.ComputerId is not null).ToList())
        {
            bool isQuiet = link.LastHeard(job.ComputerId!) < before;
            bool isScript = job.Kind == JobKind.Script;
            if (job.Delivered is null)
            {
                // What has not been taken yet may as well be done by another.
                if (engines.Find(job.EngineId) is not { } engine || (engine.IsUnready && !isScript) || (isQuiet && job.Created < before))
                {
                    CutOff(suite, job, "Its runner was not there to take it.");
                }
            }
            else if (isQuiet && job.Delivered < before)
            {
                store.Global.Runners.Find(job.ComputerId)?.Taken.RemoveAll(taken => taken.JobId == job.Id);
                CutOff(suite, job, "Its runner went quiet.");
            }

            // A suite is saved apart from what runners are to do, so one of the two may be missing after a crash.
            if (suite.Jobs.Find(job.Id) is not null && !(job.Delivered is null
                ? store.Global.Controls.Any(control => control.WorkId == job.Id)
                : store.Global.Runners.Find(job.ComputerId)?.Taken.Any(taken => taken.JobId == job.Id) == true))
            {
                CutOff(suite, job, "Its runner no longer has it.");
            }
        }
    }

    /// <inheritdoc />
    public void Sweep(SuiteState suite)
    {
        bool IsAlive(string jobId) => suite.Jobs.Find(jobId) is not null || suite.Runs.Find(jobId) is { State: RunState.Waiting or RunState.Running };

        foreach (string jobId in wanted.Keys.Where(jobId => store.Suites.All(other => other.Jobs.Find(jobId) is null)).ToList())
        {
            wanted.TryRemove(jobId, out _);
        }

        images.Sweep();
        foreach ((string jobId, Staged stage) in staged.Where(item => item.Value.Suite.Id == suite.Id).ToList())
        {
            if (!IsAlive(jobId))
            {
                staged.TryRemove(jobId, out _);
            }
        }

        // Parts no runner went on sending.
        string incoming = Path.Combine(suite.Location, "incoming");
        DateTime abandoned = (time.GetUtcNow() - incomingKept).UtcDateTime;
        foreach (string file in Directory.Exists(incoming) ? Directory.GetFiles(incoming, "*", SearchOption.AllDirectories).Where(file => File.GetLastWriteTimeUtc(file) < abandoned) : [])
        {
            store.Defer(_ =>
            {
                File.Delete(file);
                return Task.CompletedTask;
            });
        }

        // What a job left behind before a restart is found by its folder.
        string root = Path.Combine(suite.Location, "runner");
        foreach (string folder in Directory.Exists(root) ? Directory.GetDirectories(root) : [])
        {
            if (!IsAlive(Path.GetFileName(folder)))
            {
                store.Defer(_ =>
                {
                    Paths.Delete(folder);
                    return Task.CompletedTask;
                });
            }
        }
    }

    /// <inheritdoc />
    public void Remove(string runnerId)
    {
        RunnerData runner = Registration(runnerId);
        foreach (EngineData engine in store.Global.Engines.Where(engine => engine.ComputerId == runnerId).ToList())
        {
            removals.Delete(engine);
        }

        foreach (ImageEngineData engine in store.Global.ImageEngines.Where(engine => engine.ComputerId == runnerId).ToList())
        {
            removals.Delete(engine);
        }

        FailLost(runner, [], true);

        foreach (ControlData control in store.Global.Controls.Where(control => control.ComputerId == runnerId).ToList())
        {
            store.Global.Controls.Remove(control.Id);
        }

        // It stays until it has been told, so that it forgets what it keeps for this account.
        runner.IsRemoved = true;
        store.Defer(_ =>
        {
            link.Signal(runnerId);
            return Task.CompletedTask;
        });
    }

    private IReadOnlyList<RunnerAttachment> Attached(string runner, string jobId)
    {
        if (Work(runner, jobId) is not { } work)
        {
            return [];
        }

        if (work.Job.Kind == JobKind.Script)
        {
            return [.. scripts.Files(work.Suite, work.Job).Select(file => new RunnerAttachment { Id = file.Sha256, Name = file.Name })];
        }

        return [.. work.Job.AttachmentIds
            .Concat(work.Job.Joined.SelectMany(prompt => prompt.Files))
            .Distinct()
            .Select(work.Suite.Attachments.Find)
            .OfType<AttachmentData>()
            .Select(file => new RunnerAttachment { Id = file.Id, Name = file.Name })];
    }

    /// <inheritdoc />
    public Task<string?> Attachment(string runner, string jobId, string id, CancellationToken cancellation = default)
        => store.Run(
            () => Work(runner, jobId) is not { } work ? null
                : work.Job.Kind == JobKind.Script ? scripts.Files(work.Suite, work.Job).FirstOrDefault(file => file.Sha256 == id)?.Path
                : Attached(runner, jobId).Any(file => file.Id == id) ? Path.Combine(work.Suite.AttachmentFolder, id)
                : null,
            cancellation);

    // The commits a job was given of a product, which are all it may fetch.
    private Task<(SuiteRef Suite, List<string> Commits)> Given(string runner, string jobId, string productId, CancellationToken cancellation)
        => store.Run(
            () =>
            {
                (SuiteState suite, List<SourceState> sources) = Work(runner, jobId) is { } work ? (work.Suite, work.Job.Sources)
                    : Ticketed(runner, jobId) is { Run.Delivered: not null } ticketed ? (ticketed.Suite, ticketed.Run.Sources)
                    : throw DevException.Missing("The job");
                List<string> commits = [.. sources.Where(source => source.ProductId == productId).Select(source => source.Commit).Distinct()];
                return commits.Count > 0 ? (suite.Ref, commits) : throw DevException.Missing("The product");
            },
            cancellation);

    // Only work that writes files has something to push.
    private (SuiteState Suite, JobData Job) Pushing(string runner, string jobId)
        => Work(runner, jobId) is { Job.Kind: JobKind.Work or JobKind.Update or JobKind.Merge or JobKind.Fix } work ? work : throw DevException.Missing("The job");

    private RunnerData Registration(string runnerId)
        => store.Global.Runners.Find(runnerId) ?? throw new DevException("The runner was unregistered.", 403);

    private (SuiteState Suite, JobData Job)? Work(string runner, string jobId)
        => store.Global.Runners.Find(runner)?.Taken.FirstOrDefault(taken => taken.JobId == jobId) is { } taken
            && store.Suite(taken.SuiteId) is { } suite
            && suite.Jobs.Find(jobId) is { Delivered: not null } job && job.ComputerId == runner
                ? (suite, job)
                : null;

    // A provider an earlier runner does not know would have it refuse the whole answer, and never update.
    private IReadOnlyList<RunnerAccount> Accounts(string runnerId, bool isCurrent)
        => [
            .. store.Global.Engines.Where(engine => engine.ComputerId == runnerId && (isCurrent || engine.Provider != ProviderKind.Copilot)).Select(engine => new RunnerAccount
            {
                Id = engine.Id,
                Provider = engine.Provider,
                SignInId = engine.HasKey ? null : engine.SignInId,
                UsesKey = engine.HasKey,
                Server = engine.Server,
            }),
            .. store.Global.ImageEngines.Where(engine => engine.ComputerId == runnerId).Select(engine => new RunnerAccount { Id = engine.Id, UsesKey = !engine.IsLocal }),
        ];

    // What a job says while it runs: what it is at, its statuses and what it has altered so far.
    private void Said(SuiteState suite, JobData job, ReportJob request)
    {
        job.IsStarted = true;
        if (job.Kind == JobKind.Script && request.Output is not null && suite.Releases.Find(job.ReleaseId) is { } release)
        {
            scripts.Print(release, request.Output);
        }

        ChangeData? change = suite.Changes.Find(job.ChangeId);
        bool isMain = change?.JobId == job.Id;
        if (!string.IsNullOrWhiteSpace(request.Activity))
        {
            job.Activity = request.Activity;
            if (isMain)
            {
                machine.Touch(change!, null);
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            job.Activity = request.Status;
            if (isMain)
            {
                change!.Thread.Add(new()
                {
                    Id = Ids.New(),
                    Kind = ThreadEntryKind.Status,
                    Text = request.Status,
                    Time = time.GetUtcNow(),
                    AgentName = job.AgentName,
                    EngineOwnerId = job.OwnerId,
                });
                machine.Touch(change, null);
            }
        }

        if (isMain && request.HelperTask is { } task && Handed(change!, job, task))
        {
            machine.Touch(change!, null);
        }

        if (request.Pushed is { } pushed && job.Kind == JobKind.Work && change is not null)
        {
            Check(job, pushed);
            UnappliedData sent = new() { JobId = job.Id, Commit = pushed, Time = time.GetUtcNow() };

            // What is pushed before the files were asked for is what an earlier turn could not send.
            if (job.Sources.Count > 0)
            {
                job.Partial = sent;
            }
            else
            {
                change.Unapplied = sent;
            }
        }
    }

    // Notes a task the AI handed to a helper, or how one ended; false for one the job was not handed out with.
    private bool Handed(ChangeData change, JobData job, HelperTask task)
    {
        HelperData? helper = job.Helpers.FirstOrDefault(given => given.Name == task.Name);
        if ((task.Name is null ? !job.HelpsItself : helper is null) || !Enum.IsDefined(task.State))
        {
            return false;
        }

        HelperEntryData? kept = change.Thread.Select(entry => entry.Helper).OfType<HelperEntryData>().LastOrDefault(entry => entry.JobId == job.Id && entry.TaskId == task.Id);
        if (kept is null)
        {
            if (task.Id.Length is 0 or > 200 || string.IsNullOrWhiteSpace(task.Text) || change.Thread.Count(entry => entry.Helper?.JobId == job.Id) >= mostHanded)
            {
                return false;
            }

            kept = new() { JobId = job.Id, TaskId = task.Id, AgentName = helper?.AgentName };
            change.Thread.Add(new()
            {
                Id = Ids.New(),
                Kind = ThreadEntryKind.Status,
                Text = Cut(task.Text.Trim(), longestTask),
                Time = time.GetUtcNow(),
                AgentName = job.AgentName,
                EngineOwnerId = job.OwnerId,
                Helper = kept,
            });
        }

        kept.State = task.State;
        kept.Problem = task.State == HelperState.Failed && !string.IsNullOrWhiteSpace(task.Problem) ? Cut(task.Problem.Trim(), longestProblem) : null;
        return true;
    }

    private string Cut(string text, int most)
        => text.Length <= most ? text : $"{text[..most].TrimEnd()}...";

    // Counts what helpers used for the engines they were handed out on, and no others, and gives those engines.
    private List<EngineData> Used(JobData job, IReadOnlyList<HelperUse> uses)
    {
        List<EngineData> used = [];
        foreach (HelperUse use in uses)
        {
            if (job.Helpers.FirstOrDefault(helper => helper.Name == use.Name) is not { } given || engines.Find(given.EngineId) is not { } engine)
            {
                continue;
            }

            limits.Record(engine, Math.Max(0, use.Tokens), use.Windows);
            if (use.IsLimit)
            {
                limits.Refused(engine, given.Model, use.ResetsAt);
            }

            used.Add(engine);
        }

        return [.. used.DistinctBy(engine => engine.Id)];
    }

    // Which binary files a change altered, which cannot be merged with another's, only chosen between.
    private async Task<List<string>?> Binaries(ApplyWork work, CancellationToken cancellation = default)
    {
        DiffChange request = new() { Suite = work.Suite, ProductId = work.Product.ProductId, ChangeId = work.ChangeId, LineId = work.Product.LineId };
        try
        {
            ChangedFiles files = await worker.Send(request, cancellation);
            return [.. files.Files.Where(file => file.IsBinary).Select(file => file.Path)];
        }
        catch (DevException)
        {
            // What was applied stands; only the warning stays as it was.
            return null;
        }
    }

    private void Check(JobData job, string? pushed)
    {
        if (pushed is not null && pushed != job.Received)
        {
            throw new DevException("That was not pushed.");
        }
    }

    private async Task TakeIn(ApplyWork unapplied, CancellationToken cancellation)
    {
        CheckpointResult? applied = null;
        List<string>? binaries = null;
        try
        {
            applied = await worker.Send(unapplied, cancellation);
            binaries = await Binaries(unapplied, cancellation);
        }
        catch (DevException exception) when (!exception.IsPassing)
        {
            // What was sent does not fit any more; the work goes on from what the change has.
        }

        await store.Run(
            () =>
            {
                if (store.Suite(unapplied.Suite.Id)?.Changes.Find(unapplied.ChangeId) is { Unapplied: not null } change)
                {
                    change.Unapplied = null;
                    change.HasCopy |= applied is not null;
                    change.HasFiles = applied?.HasChanges ?? change.HasFiles;
                    change.BinaryPaths = binaries ?? change.BinaryPaths;
                }
            },
            cancellation);
    }

    // The run a ticket is for, and no other.
    private (SuiteState Suite, RunData Run)? Ticketed(string runner, string runId)
    {
        if (!runner.StartsWith(runStart, StringComparison.Ordinal))
        {
            return null;
        }

        string[] parts = runner.Split(':');
        return parts[2] == runId && store.Suite(parts[1]) is { } suite && suite.Runs.Find(runId) is { State: RunState.Waiting or RunState.Running } run
            ? (suite, run)
            : null;
    }

    private bool SeesSources(SuiteState suite, string userId, LineData line)
        => new[] { line.ProductId }.Concat(lines.Closure(suite, line).Select(used => used.ProductId))
            .All(productId => access.Has(suite.Data, userId, PermissionKeys.SeeFiles, suite.Products.Find(productId)));

    // In maintenance only what stops or removes is given out, and no work.
    private List<RunnerJob> Deliver(RunnerData runner, bool isCurrent)
    {
        List<RunnerJob> found = [];
        foreach (ControlData control in store.Global.Controls.Where(control => control.ComputerId == runner.Id).OrderBy(control => control.Order).ToList())
        {
            if ((control.Job is null && maintenance.IsOn) || (control.Job is null or { Kind: RunnerJobKind.DropSuite or RunnerJobKind.Install } && !isCurrent))
            {
                continue;
            }

            store.Global.Controls.Remove(control.Id);
            if (control.Job is not null)
            {
                found.Add(control.Job);
                continue;
            }

            if (store.Suite(control.SuiteId) is not { } suite || suite.Jobs.Find(control.WorkId) is not { Delivered: null } job || job.ComputerId != runner.Id)
            {
                continue;
            }

            ChangeData? change = suite.Changes.Find(job.ChangeId);
            ReleaseData? release = change is null ? suite.Releases.Find(job.ReleaseId) : null;
            LineData? line = change is null ? suite.Lines.Find(release?.LineId ?? job.LineId) : briefs.LineOf(suite, change);
            if (line is null)
            {
                suite.Jobs.Remove(job.Id);
                continue;
            }

            // A title or a summary is a question, which puts no files on the computer.
            bool isAsk = job.Kind.IsAsk;
            if (!isAsk && !SeesSources(suite, runner.UserId, line))
            {
                CutOff(suite, job, "The text engine's owner may no longer see the files.");
                continue;
            }

            found.Add(job.Kind == JobKind.Script ? scripts.ForRunner(suite, job) : jobs.ForRunner(suite, job));
            job.Delivered = time.GetUtcNow();
            job.Activity = "Working";

            // A script's copy is let go of when it ends, so it leaves nothing to drop later.
            if (!isAsk && job.Kind != JobKind.Script)
            {
                change?.RunnerIds.Add(runner.Id);
                release?.RunnerIds.Add(runner.Id);
            }

            runner.Taken.Add(new() { SuiteId = suite.Id, JobId = job.Id });
        }

        return found;
    }

    private void CutOff(SuiteState suite, JobData job, string why)
    {
        if (job.CycleId is not null)
        {
            jobs.Cancel(suite, job);
            cycles.Ended(suite, job, null, why, true);
        }
        else if (job.Kind == JobKind.Chat)
        {
            chats.Postpone(suite, job);
        }
        else if (job.ReleaseId is null)
        {
            machine.CutOff(suite, job, why);
        }
        else
        {
            releases.CutOff(suite, job);
        }
    }

    // A job this runner took and no longer speaks of will never end by itself.
    private void FailLost(RunnerData runner, HashSet<string> active, bool all = false)
    {
        DateTimeOffset before = time.GetUtcNow() - lostAfter;
        foreach (TakenData taken in runner.Taken.ToList())
        {
            SuiteState? suite = store.Suite(taken.SuiteId);
            JobData? job = suite?.Jobs.Find(taken.JobId);
            if (job is null)
            {
                runner.Taken.Remove(taken);
            }
            else if (!active.Contains(job.Id) && (all || job.Delivered < before))
            {
                runner.Taken.Remove(taken);
                CutOff(suite!, job, all ? "The runner was unregistered." : "The runner stopped before the work ended.");
            }
        }
    }

    // What was cut off while the runner could not be reached goes on there until it hears of it. A run is told by its own
    // refusals, and a runner names what it does for its other registrations too.
    private void StopUnknown(RunnerData runner, IReadOnlyList<string> active)
    {
        foreach (string jobId in active.Where(jobId => store.Suites.All(suite => suite.Jobs.Find(jobId) is null && suite.Runs.Find(jobId) is null)).Take(mostHanded))
        {
            if (!store.Global.Controls.Any(control => control.ComputerId == runner.Id && control.Job is { Kind: RunnerJobKind.Cancel } job && job.TargetJobId == jobId))
            {
                link.Queue(new() { Id = Ids.New(), ComputerId = runner.Id, Job = new() { Id = Ids.New(), Kind = RunnerJobKind.Cancel, TargetJobId = jobId, SuiteId = "", ProductId = "", ProductFolder = "", CopyKey = "" } });
            }
        }
    }

    private (SuiteRef Suite, List<TreeSource> Sources, PinChange? Pin, PrepareUpdate? Update, ApplyWork? Unapplied) Sources(string runner, string jobId)
    {
        string userId;
        SuiteState suite;
        ProductData product;
        LineData line;
        TreeRef tree;
        IReadOnlyList<ProductSource> uses;
        PinChange? pin = null;
        PrepareUpdate? update = null;
        ApplyWork? unapplied = null;
        if (Work(runner, jobId) is { } work)
        {
            userId = Registration(runner).UserId;
            suite = work.Suite;
            if (suite.Changes.Find(work.Job.ChangeId) is { } change)
            {
                product = suite.Products.Find(change.ProductId)!;
                line = briefs.LineOf(suite, change);
                tree = new() { ProductId = product.Id, ChangeId = change.Id, LineId = line.Id };
                uses = briefs.Uses(suite, line);
                if (work.Job.Kind == JobKind.Chat)
                {
                    // What running or cut off work has sent is newer than the checkpoint.
                    UnappliedData? sent = suite.Jobs.Find(change.JobId)?.Partial ?? change.Unapplied;
                    bool isSent = sent?.Commit is not null;
                    tree = isSent ? new() { ProductId = product.Id, Commit = sent!.Commit } : tree;
                    work.Job.FilesTime = isSent && sent!.Time != default ? sent.Time : change.CheckpointTime ?? time.GetUtcNow();
                    return Seen(suite, userId, product, line, tree, uses, null, null, null);
                }

                pin = new() { Suite = suite.Ref, ProductId = product.Id, LineId = line.Id, ChangeId = change.Id };
                if (work.Job.Kind is JobKind.Update or JobKind.Merge)
                {
                    update = new()
                    {
                        Suite = suite.Ref,
                        ChangeId = change.Id,
                        Product = briefs.Source(suite, line),
                        Prompt = work.Job.Prompt ?? "",
                        Title = change.Title.Length > 0 ? change.Title : "Merge a change",
                        IsMerge = work.Job.Kind == JobKind.Merge,
                        MayReject = work.Job.MayReject,
                        Credits = people.Contributors(change.CreditIds.Append(work.Job.UserId)),
                    };
                }
                else if (change.Unapplied is { Commit: not null } sent && work.Job.Kind == JobKind.Work)
                {
                    unapplied = Apply(suite, change.Id, line, sent.Commit, change.Title, change.CreditIds.Append(work.Job.UserId));
                }
            }
            else if (suite.Releases.Find(work.Job.ReleaseId) is { StepCommit: { } step } releasing && work.Job.Kind == JobKind.Script && work.Job.Step != ReleaseStep.Deploy)
            {
                // What it uses is given as release files, not as source.
                product = suite.Products.Find(releasing.ProductId)!;
                line = suite.Lines.Find(releasing.LineId)!;
                tree = new() { ProductId = product.Id, Commit = step };
                uses = [];
            }
            else if (suite.Releases.Find(work.Job.ReleaseId) is { } fixing && work.Job.Kind == JobKind.Fix)
            {
                product = suite.Products.Find(fixing.ProductId)!;
                line = suite.Lines.Find(fixing.LineId)!;
                tree = fixing.FixCommit is { } commit ? new() { ProductId = product.Id, Commit = commit } : new() { ProductId = product.Id, LineId = line.Id };
                uses = Built(suite, fixing);
            }
            else if (work.Job.Kind.ReadsOnly && suite.Lines.Find(work.Job.LineId) is { } read)
            {
                work.Job.FilesTime = time.GetUtcNow();
                return Seen(suite, userId, suite.Products.Find(read.ProductId)!, read, new() { ProductId = read.ProductId, LineId = read.Id }, briefs.Uses(suite, read), null, null, null);
            }
            else
            {
                throw DevException.Missing("The job");
            }
        }
        else if (Ticketed(runner, jobId) is { Run.Delivered: not null } found)
        {
            suite = found.Suite;
            RunData run = found.Run;
            userId = run.UserId;
            product = suite.Products.Find(run.ProductId)!;
            line = suite.Lines.Find(run.LineId)!;
            ReleaseData? release = suite.Releases.Find(run.ReleaseId);
            tree = release is not null ? new() { ProductId = product.Id, Commit = release.Commit }
                : run.ChangeId is not null ? new() { ProductId = product.Id, ChangeId = run.ChangeId }
                : new() { ProductId = product.Id, LineId = line.Id };
            uses = release is null ? briefs.Uses(suite, line) : Built(suite, release);
        }
        else
        {
            throw DevException.Missing("The job");
        }

        return Seen(suite, userId, product, line, tree, uses, pin, update, unapplied);
    }

    private (SuiteRef Suite, List<TreeSource> Sources, PinChange? Pin, PrepareUpdate? Update, ApplyWork? Unapplied) Seen(SuiteState suite, string userId, ProductData product, LineData line, TreeRef tree, IReadOnlyList<ProductSource> uses, PinChange? pin, PrepareUpdate? update, ApplyWork? unapplied)
        => !SeesSources(suite, userId, line) ? throw DevException.Forbidden("You may not see those files.") : (suite.Ref,
        [
            new() { Name = product.FolderName, LineId = line.Id, Tree = tree },
            .. uses.Select(used => new TreeSource { Name = used.Name, LineId = used.LineId, Tree = new() { ProductId = used.ProductId, LineId = used.Commit is null ? used.LineId : null, Commit = used.Commit } }),
        ], pin, update, unapplied);

    private IReadOnlyList<ProductSource> Built(SuiteState suite, ReleaseData release)
        => [.. release.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>().Select(used => new ProductSource
        {
            ProductId = used.ProductId,
            Name = suite.Products.Find(used.ProductId)!.FolderName,
            LineId = used.LineId,
            Commit = used.Commit,
        })];

    private ApplyWork Apply(SuiteState suite, string changeId, LineData line, string? commit, string title, IEnumerable<string> credits)
        => new()
        {
            Suite = suite.Ref,
            ChangeId = changeId,
            Product = briefs.Source(suite, line),
            Commit = commit,
            Title = title,
            Credits = people.Contributors(credits),
        };

    // Only work that writes files commits, only in the product worked on; an update or a merge is taken whole or not at all.
    // A runner from before work was pushed handed over files instead, which must not pass for having altered nothing, and
    // one from before work reported on itself names a rejection only in its summary, which must not pass for a merge.
    private bool IsOutdated(string runner, FinishJob request)
    {
        if (Work(runner, request.JobId) is not { } work)
        {
            return false;
        }

        bool isUnreported = request is { Success: true, Paused: false, Report: null } && work.Job is { Kind: JobKind.Merge, MayReject: true };
        if (!isUnreported && (request.Other is not { } other || !((string[])["changed", "deleted", "outputFiles"]).Any(name => other.TryGetValue(name, out JsonElement files) && files.ValueKind == JsonValueKind.Array && files.GetArrayLength() > 0)))
        {
            return false;
        }

        Registration(runner).Taken.RemoveAll(taken => taken.JobId == work.Job.Id);
        if (engines.Find(work.Job.EngineId) is { } engine && (request.Tokens > 0 || request.Windows.Count > 0))
        {
            limits.Record(engine, request.Tokens, request.Windows);
        }

        Used(work.Job, request.HelperUses);
        CutOff(work.Suite, work.Job, "Its runner had another version.");
        return true;
    }

    private Outcome Result(string runner, FinishJob request)
    {
        if (Work(runner, request.JobId) is not { } work)
        {
            return new(null, JobKind.Work);
        }

        (SuiteState suite, JobData job) = work;
        if (job.Kind.ReadsOnly || job.Kind.IsAsk)
        {
            return new(null, job.Kind);
        }

        if (job.Kind == JobKind.Script)
        {
            return new(null, job.Kind, Stage(runner, job.Id, suite.Ref));
        }

        ChangeData? change = suite.Changes.Find(job.ChangeId);
        ReleaseData? release = change is null ? suite.Releases.Find(job.ReleaseId) : null;
        bool isWhole = job.Kind is JobKind.Update or JobKind.Merge or JobKind.Fix;
        bool isWanted = job.Kind == JobKind.Work || (isWhole && request.Success && !request.Paused);
        if (!isWanted || (change is null ? release?.JobId != job.Id : change.JobId != job.Id) || (job.Kind == JobKind.Merge && Rejection(job, request) is not null))
        {
            return new(null, job.Kind);
        }

        LineData line = change is null ? suite.Lines.Find(release!.LineId)! : briefs.LineOf(suite, change);
        Check(job, request.Pushed);
        ApplyWork apply = Apply(
            suite,
            change?.Id ?? $"fix-{release!.Id}",
            line,
            request.Pushed,
            change?.Title ?? $"Fix before release {release!.Version}",
            change is null ? [release!.UserId] : change.CreditIds.Append(job.UserId));
        return new(apply, job.Kind);
    }

    // The files a script handed back, as they arrived; what was not sent, or is no single name, is left out.
    private async Task<List<WorkerFile>> Handed(Staged stage, IReadOnlyList<HandedFile> handed, CancellationToken cancellation)
    {
        List<WorkerFile> files = [];
        string folder = Path.Combine(stage.Folder, "work");
        foreach (string name in handed.Select(file => file.Name).Distinct().Where(name => name == Path.GetFileName(name) && File.Exists(Path.Combine(folder, name))))
        {
            if (stage.Known.TryGetValue(name, out WorkerFile? known))
            {
                files.Add(known);
                continue;
            }

            await using FileStream content = File.OpenRead(Path.Combine(folder, name));
            files.Add(new() { Name = name, Size = content.Length, Sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellation)) });
        }

        return files;
    }

    private string? Rejection(JobData job, FinishJob request)
        => job.MayReject ? request.Report?.Rejection : null;

    private void Conclude(string runner, FinishJob request, CheckpointResult? applied, MergeOutcome? merged, string? problem, List<string>? binaries, List<WorkerFile> files)
    {
        if (Ticketed(runner, request.JobId) is { Run.Delivered: not null } found)
        {
            (SuiteState owner, RunData run) = found;
            if (request.Files.Count > 0)
            {
                actions.Print(run, $"\nSaved to your downloads folder: {string.Join(", ", request.Files.Select(file => file.Name))}\n");
            }

            actions.Finish(owner, run, request.Success, request.Success ? null : request.Error ?? "The run failed.");
            return;
        }

        if (Work(runner, request.JobId) is not { } work)
        {
            return;
        }

        (SuiteState suite, JobData job) = work;
        Registration(runner).Taken.RemoveAll(taken => taken.JobId == job.Id);
        job.IsStarted = !request.IsUnprompted;
        EngineData? engine = engines.Find(job.EngineId);
        if (engine is not null)
        {
            limits.Came(engine, job.Model, request.Model);
        }

        if (engine is not null && (request.Tokens > 0 || request.Windows.Count > 0))
        {
            limits.Record(engine, request.Tokens, request.Windows);
        }

        // Before the work goes on, so that it starts again without a helper whose engine is at its limit.
        List<EngineData> helped = Used(job, request.HelperUses);

        // Paused with an error is what a runner says of a usage limit.
        bool isLimit = request.Paused && request.Error is not null;
        if (isLimit && engine is not null)
        {
            limits.Refused(engine, job.Model, request.ResetsAt);
        }

        // What was not handed out yet has nothing to join any more.
        foreach (ControlData control in store.Global.Controls.Where(control => control.Job?.TargetJobId == job.Id).ToList())
        {
            store.Global.Controls.Remove(control.Id);
        }

        if (job.CycleId is not null)
        {
            cycles.Ended(suite, job, request.Success ? request.Summary : null, request.Error, isLimit);
        }
        else if (job.Kind == JobKind.Chat)
        {
            chats.Ended(suite, job, request.Success ? request.Summary : null, request.Error);
        }
        else if (suite.Changes.Find(job.ChangeId) is { } change)
        {
            // A prompt sent too late for the work, or that it refused, is queued again.
            if (request.Joined is { } joined)
            {
                foreach (PromptData prompt in job.Joined.Where(prompt => !joined.Contains(prompt.Id)).ToList())
                {
                    machine.Return(suite, change, prompt);
                }
            }

            change.BinaryPaths = binaries ?? change.BinaryPaths;
            Conclude(suite, change, job, request, applied, merged, problem);
        }
        else if (job.Kind == JobKind.Script)
        {
            string folder = Path.Combine(suite.Location, "runner", job.Id, "work");
            releases.Ran(suite, job, request.Success, request.Error ?? "The runner reports a failure.", files, folder, request.IsUnprompted);
        }
        else if (problem is not null)
        {
            releases.Failed(suite, job, problem);
        }
        else if (request.Paused)
        {
            releases.CutOff(suite, job);
        }
        else if (request.Success)
        {
            releases.Completed(suite, job, request.Summary ?? "", applied?.Commit);
        }
        else
        {
            releases.Failed(suite, job, request.Error ?? "The runner reports a failure.");
        }

        if (engine is not null)
        {
            HoldToLimit(engine);
        }

        helped.ForEach(HoldToLimit);
    }

    // An engine's usage counts over every suite it works in.
    private void HoldToLimit(EngineData engine)
    {
        foreach (SuiteState other in store.Suites.ToList())
        {
            machine.PauseOverLimit(other, engine);
        }
    }

    private void Conclude(SuiteState suite, ChangeData change, JobData job, FinishJob request, CheckpointResult? applied, MergeOutcome? merged, string? problem)
    {
        change.HasCopy |= applied is not null;
        if (applied is not null)
        {
            // All of it is in, so nothing sent on the way is left to take.
            job.Partial = null;
        }

        if (problem is not null)
        {
            machine.Failed(suite, job, problem);
        }
        else if (request.Paused)
        {
            if (request.Error is null)
            {
                machine.Paused(suite, job);
            }
            else
            {
                machine.LimitReached(suite, job, request.ResetsAt);
            }

            if (job.Kind == JobKind.Work)
            {
                machine.Altered(change, applied?.Commit);
                change.Commit = applied?.Commit ?? change.Commit;
                change.HasFiles = applied?.HasChanges ?? change.HasFiles;
            }
        }
        else if (job.Kind == JobKind.Merge && Rejection(job, request) is { } rejection)
        {
            machine.Rejected(suite, job, rejection);
        }
        else if (!request.Success)
        {
            machine.Failed(suite, job, request.Error ?? "The runner reports a failure.");
        }
        else if (job.Kind != JobKind.Merge)
        {
            machine.Completed(suite, job, request.Summary ?? "", applied?.Commit, applied?.HasChanges ?? change.HasFiles, report: request.Report);
        }
        else if (merged is not { Problem: null })
        {
            machine.MergeAgain(suite, job, merged?.Problem ?? "It was no longer under way.");
        }
        else
        {
            machine.Completed(suite, job, request.Summary ?? "", merged.Commit, merged.HasChanges, merged.Altered, request.Report);
        }
    }

    // Where what the runner sends of a job goes, once the job is its own and the name leads nowhere else.
    private async Task<Staged> Staging(string runner, string jobId, string name, CancellationToken cancellation = default)
    {
        if (!Paths.IsSafe(name))
        {
            throw new DevException("That is not a path of the product.");
        }

        SuiteRef suite = await store.Run(
            () => Work(runner, jobId) is { } found ? found.Suite.Ref : throw DevException.Missing("The job"),
            cancellation);
        return Stage(runner, jobId, suite);
    }

    private Staged Stage(string runner, string jobId, SuiteRef suite)
    {
        Staged stage = staged.GetOrAdd(jobId, _ => new() { Runner = runner, Suite = suite, Folder = Path.Combine(suite.Location, "runner", jobId) });
        return stage.Runner == runner ? stage : throw DevException.Missing("The job");
    }

    /// <summary>What a finished job has for the worker to take in.</summary>
    /// <param name="Apply">What was altered, or null for nothing to take in.</param>
    /// <param name="Kind">What the job was.</param>
    /// <param name="Stage">For a script, where what it handed back is.</param>
    private sealed record Outcome(ApplyWork? Apply, JobKind Kind, Staged? Stage = null);

    /// <summary>What one job has on the server.</summary>
    private sealed record Staged
    {
        /// <summary>Who does the job.</summary>
        public required string Runner { get; init; }

        /// <summary>The suite.</summary>
        public required SuiteRef Suite { get; init; }

        /// <summary>The folder for what the runner sends.</summary>
        public required string Folder { get; init; }

        /// <summary>The files taken from releases that have them, by name.</summary>
        public ConcurrentDictionary<string, WorkerFile> Known { get; } = new();
    }
}
