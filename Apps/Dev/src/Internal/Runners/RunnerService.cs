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

    /// <summary>Gets the content of a file of a job's list.</summary>
    /// <param name="runner">Who asks.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="sha256">The content's checksum.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The content and its size, or null when the job has no such file.</returns>
    Task<(Stream Content, long Size)?> Blob(string runner, string jobId, string sha256, CancellationToken cancellation = default);

    /// <summary>Shows a runner that this is the Dev that knows its token.</summary>
    /// <param name="request">Whose token, and what to prove it over.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The proof.</returns>
    Task<ServerProof> Prove(ProveServer request, CancellationToken cancellation = default);

    /// <summary>Removes what a suite's jobs that are gone left on the server.</summary>
    /// <param name="suite">The suite.</param>
    void Sweep(SuiteState suite);

    /// <summary>Takes in a file a local engine altered.</summary>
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

    /// <summary>Ends a job.</summary>
    /// <param name="runner">The runner.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Finish(string runner, FinishJob request, CancellationToken cancellation = default);

    /// <summary>Has the image engine of a job make images.</summary>
    /// <param name="runner">The runner doing the job.</param>
    /// <param name="request">The request, asked again the same until it is done.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The images, or that they are not made yet.</returns>
    Task<ImageAnswer> Image(string runner, MakeImage request, CancellationToken cancellation = default);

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
    private readonly TimeSpan imageWait = TimeSpan.FromSeconds(45);
    private readonly TimeSpan imageLimit = TimeSpan.FromMinutes(15);
    private readonly string ticketStart = "run.";
    private readonly string runStart = "run:";
    private readonly ConcurrentDictionary<string, Staged> staged = new();
    private readonly ConcurrentDictionary<string, Task<ReportAnswer>> images = new();
    private readonly IStore store;
    private readonly IHostApplicationLifetime lifetime;
    private readonly IPairing pairing;
    private readonly IRunnerDownloads downloads;
    private readonly IPeople people;
    private readonly IAccess access;
    private readonly IBriefs briefs;
    private readonly IJobs jobs;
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

    /// <summary>Creates it.</summary>
    /// <param name="store">The state.</param>
    /// <param name="pairing">The registration codes.</param>
    /// <param name="downloads">The runner packages.</param>
    /// <param name="people">The users.</param>
    /// <param name="access">The permissions.</param>
    /// <param name="briefs">What the AI is given.</param>
    /// <param name="jobs">The jobs.</param>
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
    /// <param name="lifetime">Says when the module stops.</param>
    /// <param name="maintenance">Says when no work is given out.</param>
    public RunnerService(IStore store, IPairing pairing, IRunnerDownloads downloads, IPeople people, IAccess access, IBriefs briefs, IJobs jobs, IActions actions, IChangeMachine machine, IReleases releases, IReleaseScripts scripts, IEngineLimits limits, IEngines engines, IRemovals removals, ILineRules lines, IWorkerClient worker, IRunnerAsks asks, IRunnerLink link, TimeProvider time, IFreeUpdates updates, IHostApplicationLifetime lifetime, IMaintenance maintenance)
    {
        this.store = store;
        this.lifetime = lifetime;
        this.maintenance = maintenance;
        this.pairing = pairing;
        this.downloads = downloads;
        this.people = people;
        this.access = access;
        this.briefs = briefs;
        this.jobs = jobs;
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

        return await store.Run(
            // One that was unregistered is still let in to be told so, its account deleted or not.
            () => store.Global.Runners.FirstOrDefault(runner => runner.TokenHash == hash) is { } found && (found.IsRemoved || people.Find(found.UserId) is not null) ? found.Id : null,
            cancellation);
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
                return true;
            },
            cancellation);
        if (!isThere)
        {
            return Answer([], [], true);
        }

        // One of another version would not understand what is new in this one.
        bool isCurrent = downloads.Version("linux") is { Length: > 0 } current && request.Version == current;
        using IDisposable polling = link.Polling(runnerId);
        DateTimeOffset until = time.GetUtcNow() + pollWait;
        while (true)
        {
            // Asked before looking, so that what is queued meanwhile wakes this.
            Task signalled = link.Signalled(runnerId);
            (List<RunnerJob> found, bool isRemoved, engineCount, accounts) = await store.Run(
                () => store.Global.Runners.Find(runnerId) is { IsRemoved: false } runner
                    ? (Deliver(runner, isCurrent), false, store.Global.Engines.Count(engine => engine.ComputerId == runnerId), Accounts(runnerId))
                    : (new List<RunnerJob>(), true, 0, []),
                cancellation);
            IReadOnlyList<RunnerQuery> asked = asks.Take(runnerId);
            TimeSpan left = until - time.GetUtcNow();

            // A removed runner is told so by its next poll, and one whose engines are gone or new at once, for the machine they run in.
            if (found.Count > 0 || asked.Count > 0 || isRemoved || left <= TimeSpan.Zero || (request.Engines is { } known && known != engineCount))
            {
                return Answer(found, asked, false);
            }

            // A held request ends when the module stops, which the portal does not wait long for.
            using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.ApplicationStopping);
            await Task.WhenAny(signalled, Task.Delay(left, time, ending.Token));
            cancellation.ThrowIfCancellationRequested();
            if (lifetime.ApplicationStopping.IsCancellationRequested)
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
                    || (run.ChangeId is not null && !access.Has(suite.Data, run.UserId, PermissionKeys.SeeChanges, product)))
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

        // The files stay where the suite keeps them, and each is read from there when it is fetched.
        SourceListing listing = await worker.Send(new ListSources { Suite = suite, Sources = sources }, cancellation);
        Staged stage = Stage(runner, jobId, suite);
        stage.Blobs.Clear();
        foreach (StoredSource file in listing.Files)
        {
            stage.Blobs[file.File.Sha256] = file;
        }

        return new()
        {
            Files = [.. listing.Files.Select(file => file.File)],
            Attachments = await store.Run(() => Attached(runner, jobId), cancellation),
            Prompt = prompt,
        };
    }

    /// <inheritdoc />
    public async Task<(Stream Content, long Size)?> Blob(string runner, string jobId, string sha256, CancellationToken cancellation = default)
    {
        if (!staged.TryGetValue(jobId, out Staged? stage) || stage.Runner != runner || !stage.Blobs.TryGetValue(sha256, out StoredSource? file))
        {
            return await Attachment(runner, jobId, sha256, cancellation);
        }

        Stream content = await worker.Read(new ReadSource { Suite = stage.Suite, ProductId = file.ProductId, Object = file.Object, IsLfs = file.IsLfs }, cancellation);
        return (content, file.File.Size);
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
        string target = Path.Combine(await Staging(runner, jobId, name, cancellation), "work", name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using FileStream file = File.Create(target);
        await content.CopyToAsync(file, cancellation);
    }

    /// <inheritdoc />
    public async Task<string> PartFolder(string runner, string jobId, string name, CancellationToken cancellation = default)
        => Path.Combine(await Staging(runner, jobId, name, cancellation), "parts");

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
                        limits.Record(engine, Math.Max(0, request.Tokens), request.Windows);
                        HoldToLimit(engine);
                    }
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
    public async Task<ImageAnswer> Image(string runner, MakeImage request, CancellationToken cancellation = default)
    {
        string key = $"{request.JobId}/{request.Image.Id}";
        (string engineId, string runnerId, RunnerQuery? query, string? problem) = await store.Run(() => Ask(runner, request), cancellation);
        if (query is null)
        {
            images.TryRemove(key, out _);
            return new() { IsDone = true, Problem = problem };
        }

        Task<ReportAnswer> answered = images.GetOrAdd(key, _ => asks.Ask(runnerId, query, imageLimit, CancellationToken.None));
        using CancellationTokenSource ending = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.ApplicationStopping);
        await Task.WhenAny(answered, Task.Delay(imageWait, time, ending.Token));
        cancellation.ThrowIfCancellationRequested();
        if (!answered.IsCompleted)
        {
            return new();
        }

        images.TryRemove(key, out _);
        ReportAnswer answer = await answered;
        if (answer.Images.Count > 0)
        {
            await store.Run(
                () =>
                {
                    if (engines.FindImages(engineId) is { } engine)
                    {
                        limits.Record(engine, answer.Images.Count);
                    }
                },
                cancellation);
        }

        return new() { IsDone = true, Images = answer.Images, Problem = answer.Images.Count > 0 ? null : answer.Problem ?? "No image was made." };
    }

    /// <inheritdoc />
    public async Task Finish(string runner, FinishJob request, CancellationToken cancellation = default)
    {
        Outcome outcome = await store.Run(() => Result(runner, request), cancellation);
        List<WorkerFile> files = outcome.Folder is null ? [] : await Handed(outcome.Folder, request.OutputFiles, cancellation);
        CheckpointResult? applied = null;
        MergeOutcome? merged = null;
        string? problem = null;
        List<string>? binaries = null;
        if (outcome.Apply is { } apply)
        {
            try
            {
                Directory.CreateDirectory(apply.Folder);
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
            catch (DevException exception)
            {
                problem = $"The work could not be taken in: {exception.Message}";
            }
        }

        bool isKept = await store.Run(() => Conclude(runner, request, applied, merged, problem, binaries, files), cancellation);
        if (!isKept && staged.TryRemove(request.JobId, out Staged? stage))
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
        }
    }

    /// <inheritdoc />
    public void Sweep(SuiteState suite)
    {
        bool IsAlive(string jobId) => suite.Jobs.Find(jobId) is not null || suite.Runs.Find(jobId) is { State: RunState.Waiting or RunState.Running }
            || suite.Changes.Any(change => change.Unapplied?.JobId == jobId);

        foreach ((string jobId, Staged stage) in staged.Where(item => item.Value.Suite.Id == suite.Id).ToList())
        {
            if (!IsAlive(jobId))
            {
                staged.TryRemove(jobId, out _);
            }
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

    // Only the files of what was asked of a runner's own job, which it has while it does the job.
    private async Task<(Stream Content, long Size)?> Attachment(string runner, string jobId, string attachmentId, CancellationToken cancellation)
    {
        string? path = await store.Run(
            () =>
            {
                if (Work(runner, jobId) is not { } work)
                {
                    return null;
                }

                return work.Job.Kind == JobKind.Script ? scripts.Files(work.Suite, work.Job).FirstOrDefault(file => file.Sha256 == attachmentId)?.Path
                    : Attached(runner, jobId).Any(file => file.Id == attachmentId) ? Path.Combine(work.Suite.AttachmentFolder, attachmentId)
                    : null;
            },
            cancellation);
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        FileStream content = File.OpenRead(path);
        return (content, content.Length);
    }

    private RunnerData Registration(string runnerId)
        => store.Global.Runners.Find(runnerId) ?? throw new DevException("The runner was unregistered.", 403);

    private (SuiteState Suite, JobData Job)? Work(string runner, string jobId)
        => store.Global.Runners.Find(runner)?.Taken.FirstOrDefault(taken => taken.JobId == jobId) is { } taken
            && store.Suite(taken.SuiteId) is { } suite
            && suite.Jobs.Find(jobId) is { Delivered: not null } job && job.ComputerId == runner
                ? (suite, job)
                : null;

    private IReadOnlyList<RunnerAccount> Accounts(string runnerId)
        => [
            .. store.Global.Engines.Where(engine => engine.ComputerId == runnerId).Select(engine => new RunnerAccount
            {
                Id = engine.Id,
                Provider = engine.Provider,
                SignInId = engine.HasKey ? null : engine.SignInId,
                UsesKey = engine.HasKey,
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

        if (request.Changed is not null && job.Kind == JobKind.Work && change is not null)
        {
            string folder = suite.Products.Find(change.ProductId)!.FolderName;
            List<SourceFile> changed = [.. request.Changed.Where(file => file.Product == folder)];
            List<string> deleted = [.. request.Deleted ?? []];
            Check(changed, deleted);
            job.Partial = new() { JobId = job.Id, Changed = changed, Deleted = deleted };
        }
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

    private void Check(IReadOnlyList<SourceFile> changed, IReadOnlyList<string> deleted)
    {
        if (changed.Any(file => !Paths.IsSafe(file.Path)) || deleted.Any(path => !Paths.IsSafe(path)))
        {
            throw new DevException("That is not a path of the product.");
        }
    }

    private async Task TakeIn(ApplyWork unapplied, CancellationToken cancellation)
    {
        CheckpointResult? applied = null;
        List<string>? binaries = null;
        try
        {
            if (Directory.Exists(unapplied.Folder))
            {
                applied = await worker.Send(unapplied, cancellation);
                binaries = await Binaries(unapplied, cancellation);
            }
        }
        catch (DevException)
        {
            // What was sent does not fit any more; the work goes on from what the change has.
        }

        await store.Run(
            () =>
            {
                if (store.Suite(unapplied.Suite.Id)?.Changes.Find(unapplied.ChangeId) is { Unapplied: { } sent } change)
                {
                    change.Unapplied = null;
                    change.HasCopy |= applied is not null;
                    change.HasFiles = applied?.HasChanges ?? change.HasFiles;
                    change.BinaryPaths = binaries ?? change.BinaryPaths;

                    string folder = Path.Combine(unapplied.Suite.Location, "runner", sent.JobId);
                    staged.TryRemove(sent.JobId, out _);
                    store.Defer(_ =>
                    {
                        Paths.Delete(folder);
                        return Task.CompletedTask;
                    });
                }
            },
            cancellation);
    }

    private (string EngineId, string RunnerId, RunnerQuery? Query, string? Problem) Ask(string runner, MakeImage request)
    {
        if (Work(runner, request.JobId) is not { } work || work.Job.Image is not { } use)
        {
            return ("", "", null, "This work makes no images.");
        }

        if (engines.FindImages(use.ImageEngineId) is not { } engine || !engines.IsReady(engine))
        {
            return ("", "", null, "No image can be made just now: the image engine is not there.");
        }

        if (limits.IsOver(engine, engine.OwnerId == work.Job.UserId && work.Job.IsOwn))
        {
            return ("", "", null, "No image can be made just now: the image engine is at its limit.");
        }

        RunnerQuery query = new()
        {
            Id = Ids.New(),
            Kind = RunnerQueryKind.Image,
            Place = store.Global.Runners.Find(engine.ComputerId)?.Name ?? "The runner",
            Provider = ProviderKind.Claude,
            EngineId = engine.Id,
            Image = request.Image with
            {
                Count = Math.Clamp(request.Image.Count, 1, 4),
                Quality = use.Quality ?? request.Image.Quality,
                IsLocal = engine.IsLocal,
                Server = engine.Server,
                Model = use.Model ?? engine.Model,
            },
        };
        return (engine.Id, engine.ComputerId, query, null);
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
            if ((control.Job is null && maintenance.IsOn) || (control.Job?.Kind == RunnerJobKind.DropSuite && !isCurrent))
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
            if (change is null && release is null)
            {
                suite.Jobs.Remove(job.Id);
                continue;
            }

            // A title or a summary is a question, which puts no files on the computer.
            bool isAsk = job.Kind is JobKind.Title or JobKind.Highlights;
            if (!isAsk && !SeesSources(suite, runner.UserId, change is null ? suite.Lines.Find(release!.LineId)! : briefs.LineOf(suite, change)))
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
        if (job.ReleaseId is null)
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
                else if (change.Unapplied is { } sent && work.Job.Kind == JobKind.Work)
                {
                    unapplied = Apply(suite, change.Id, line, sent.Changed, sent.Deleted, Path.Combine(suite.Location, "runner", sent.JobId, "work"), change.Title, change.CreditIds.Append(work.Job.UserId));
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

        if (!SeesSources(suite, userId, line))
        {
            throw DevException.Forbidden("You may not see those files.");
        }

        return (suite.Ref,
        [
            new() { Name = product.FolderName, Tree = tree },
            .. uses.Select(used => new TreeSource { Name = used.Name, Tree = new() { ProductId = used.ProductId, LineId = used.Commit is null ? used.LineId : null, Commit = used.Commit } }),
        ], pin, update, unapplied);
    }

    private IReadOnlyList<ProductSource> Built(SuiteState suite, ReleaseData release)
        => [.. release.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>().Select(used => new ProductSource
        {
            ProductId = used.ProductId,
            Name = suite.Products.Find(used.ProductId)!.FolderName,
            LineId = used.LineId,
            Commit = used.Commit,
        })];

    private ApplyWork Apply(SuiteState suite, string changeId, LineData line, IReadOnlyList<SourceFile> changed, IReadOnlyList<string> deleted, string folder, string title, IEnumerable<string> credits)
        => new()
        {
            Suite = suite.Ref,
            ChangeId = changeId,
            Product = briefs.Source(suite, line),
            Folder = folder,
            Changed = changed,
            Deleted = deleted,
            Title = title,
            Credits = people.Contributors(credits),
        };

    // Only work that writes files commits, only in the product worked on; an update or a merge is taken whole or not at all.
    private Outcome Result(string runner, FinishJob request)
    {
        if (Work(runner, request.JobId) is not { } work)
        {
            return new(null, JobKind.Work);
        }

        (SuiteState suite, JobData job) = work;
        if (job.Kind == JobKind.Script)
        {
            return new(null, job.Kind, Path.Combine(Stage(runner, job.Id, suite.Ref).Folder, "work"));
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
        ProductData product = suite.Products.Find(change?.ProductId ?? release!.ProductId)!;
        List<SourceFile> changed = [.. request.Changed.Where(file => file.Product == product.FolderName)];
        List<string> deleted = [.. request.Deleted];
        Check(changed, deleted);
        ApplyWork apply = Apply(
            suite,
            change?.Id ?? $"fix-{release!.Id}",
            line,
            changed,
            deleted,
            Path.Combine(Stage(runner, job.Id, suite.Ref).Folder, "work"),
            change?.Title ?? $"Fix before release {release!.Version}",
            change is null ? [release!.UserId] : change.CreditIds.Append(job.UserId));
        return new(apply, job.Kind);
    }

    // The files a script handed back, as they arrived; what was not sent, or is no single name, is left out.
    private async Task<List<WorkerFile>> Handed(string folder, IReadOnlyList<string> names, CancellationToken cancellation)
    {
        List<WorkerFile> files = [];
        foreach (string name in names.Distinct().Where(name => name == Path.GetFileName(name) && File.Exists(Path.Combine(folder, name))))
        {
            await using FileStream content = File.OpenRead(Path.Combine(folder, name));
            files.Add(new() { Name = name, Size = content.Length, Sha256 = Convert.ToHexStringLower(await SHA256.HashDataAsync(content, cancellation)) });
        }

        return files;
    }

    private string? Rejection(JobData job, FinishJob request)
        => !job.MayReject || !request.Success || request.Summary is not { } reply ? null
            : reply.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith("REJECT:", StringComparison.Ordinal))?["REJECT:".Length..].Trim()
                is { Length: > 0 } reason && !reason.Equals("none", StringComparison.OrdinalIgnoreCase) ? reason : null;

    // Returns whether what was sent is still to be taken in, so that it must not be removed.
    private bool Conclude(string runner, FinishJob request, CheckpointResult? applied, MergeOutcome? merged, string? problem, List<string>? binaries, List<WorkerFile> files)
    {
        if (Ticketed(runner, request.JobId) is { Run.Delivered: not null } found)
        {
            (SuiteState owner, RunData run) = found;
            if (request.OutputFiles.Count > 0)
            {
                actions.Print(run, $"\nSaved to your downloads folder: {string.Join(", ", request.OutputFiles)}\n");
            }

            actions.Finish(owner, run, request.Success, request.Success ? null : request.Error ?? "The run failed.");
            return false;
        }

        if (Work(runner, request.JobId) is not { } work)
        {
            return store.Suites.Any(suite => suite.Changes.Any(change => change.Unapplied?.JobId == request.JobId));
        }

        (SuiteState suite, JobData job) = work;
        Registration(runner).Taken.RemoveAll(taken => taken.JobId == job.Id);
        job.IsStarted = !request.IsUnprompted;
        EngineData? engine = engines.Find(job.EngineId);
        if (engine is not null && (request.Tokens > 0 || request.Windows.Count > 0))
        {
            limits.Record(engine, request.Tokens, request.Windows);
        }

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

        if (suite.Changes.Find(job.ChangeId) is { } change)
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

        return suite.Changes.Any(change => change.Unapplied?.JobId == request.JobId);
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
        else if (!request.Success)
        {
            machine.Failed(suite, job, request.Error ?? "The runner reports a failure.");
        }
        else if (job.Kind != JobKind.Merge)
        {
            machine.Completed(suite, job, request.Summary ?? "", applied?.Commit, applied?.HasChanges ?? change.HasFiles);
        }
        else if (Rejection(job, request) is { } rejection)
        {
            machine.Rejected(suite, job, rejection);
        }
        else if (merged is not { Problem: null })
        {
            machine.MergeAgain(suite, job, merged?.Problem ?? "It was no longer under way.");
        }
        else
        {
            machine.Completed(suite, job, request.Summary ?? "", merged.Commit, merged.HasChanges, merged.Altered);
        }
    }

    // Where what the runner sends of a job goes, once the job is its own and the name leads nowhere else.
    private async Task<string> Staging(string runner, string jobId, string name, CancellationToken cancellation = default)
    {
        if (!Paths.IsSafe(name))
        {
            throw new DevException("That is not a path of the product.");
        }

        SuiteRef suite = await store.Run(
            () => Work(runner, jobId) is { } found ? found.Suite.Ref : throw DevException.Missing("The job"),
            cancellation);
        return Stage(runner, jobId, suite).Folder;
    }

    private Staged Stage(string runner, string jobId, SuiteRef suite)
    {
        Staged stage = staged.GetOrAdd(jobId, _ => new() { Runner = runner, Suite = suite, Folder = Path.Combine(suite.Location, "runner", jobId) });
        return stage.Runner == runner ? stage : throw DevException.Missing("The job");
    }

    /// <summary>What a finished job has for the worker to take in.</summary>
    /// <param name="Apply">What was altered, or null for nothing to take in.</param>
    /// <param name="Kind">What the job was.</param>
    /// <param name="Folder">For a script, the folder what it handed back is in.</param>
    private sealed record Outcome(ApplyWork? Apply, JobKind Kind, string? Folder = null);

    /// <summary>What one job has on the server.</summary>
    private sealed record Staged
    {
        /// <summary>Who does the job.</summary>
        public required string Runner { get; init; }

        /// <summary>The suite.</summary>
        public required SuiteRef Suite { get; init; }

        /// <summary>The folder for what the runner sends.</summary>
        public required string Folder { get; init; }

        /// <summary>The files it may fetch, by checksum.</summary>
        public ConcurrentDictionary<string, StoredSource> Blobs { get; } = new();
    }
}
