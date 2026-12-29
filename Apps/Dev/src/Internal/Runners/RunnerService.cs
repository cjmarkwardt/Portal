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

    /// <summary>Unregisters a runner: its engines leave every suite and what it was doing fails.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <remarks>Only within <see cref="IStore.Run{T}" />.</remarks>
    void Remove(string runnerId);
}

/// <inheritdoc />
internal sealed class RunnerService : IRunnerService
{
    private readonly TimeSpan pollWait = TimeSpan.FromSeconds(50);
    private readonly TimeSpan lostAfter = TimeSpan.FromMinutes(1);
    private readonly TimeSpan savedEvery = TimeSpan.FromMinutes(10);
    private readonly TimeSpan runHeardEvery = TimeSpan.FromSeconds(30);
    private readonly string ticketStart = "run.";
    private readonly string runStart = "run:";
    private readonly ConcurrentDictionary<string, Staged> staged = new();
    private readonly IStore store;
    private readonly IPairing pairing;
    private readonly IRunnerDownloads downloads;
    private readonly IPeople people;
    private readonly IAccess access;
    private readonly IBriefs briefs;
    private readonly IJobs jobs;
    private readonly IActions actions;
    private readonly IChangeMachine machine;
    private readonly IEngineLimits limits;
    private readonly IEngines engines;
    private readonly ILocalEngines local;
    private readonly ILineRules lines;
    private readonly IWorkerClient worker;
    private readonly IRunnerAsks asks;
    private readonly IRunnerLink link;
    private readonly TimeProvider time;
    private readonly IFreeUpdates updates;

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
    /// <param name="limits">The engine limits.</param>
    /// <param name="engines">The suites' engines.</param>
    /// <param name="local">The local engines.</param>
    /// <param name="lines">The line rules.</param>
    /// <param name="worker">The worker.</param>
    /// <param name="asks">What runners are asked.</param>
    /// <param name="link">Which runners are connected.</param>
    /// <param name="time">The clock.</param>
    /// <param name="updates">The updates that need no AI.</param>
    public RunnerService(IStore store, IPairing pairing, IRunnerDownloads downloads, IPeople people, IAccess access, IBriefs briefs, IJobs jobs, IActions actions, IChangeMachine machine, IEngineLimits limits, IEngines engines, ILocalEngines local, ILineRules lines, IWorkerClient worker, IRunnerAsks asks, IRunnerLink link, TimeProvider time, IFreeUpdates updates)
    {
        this.store = store;
        this.pairing = pairing;
        this.downloads = downloads;
        this.people = people;
        this.access = access;
        this.briefs = briefs;
        this.jobs = jobs;
        this.actions = actions;
        this.machine = machine;
        this.limits = limits;
        this.engines = engines;
        this.local = local;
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
                // Registering again, such as after the runner lost its files, keeps the engines of the registration.
                if (store.Global.Runners.FirstOrDefault(runner => runner.UserId == userId && runner.MachineId == request.MachineId && !runner.IsRemoved) is { } known)
                {
                    known.TokenHash = Ids.Hash(token);
                    known.Name = name;
                    known.IsIsolationReady = request.IsIsolationReady;
                    known.IsolationProblem = request.IsolationProblem;
                    return known.Id;
                }

                RunnerData added = new() { Id = Ids.New(), UserId = userId, MachineId = request.MachineId, Name = name, Platform = request.Platform, TokenHash = Ids.Hash(token), LastSeen = time.GetUtcNow(), IsIsolationReady = request.IsIsolationReady, IsolationProblem = request.IsolationProblem };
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
            () => store.Global.Runners.FirstOrDefault(runner => runner.TokenHash == hash) is { } found && people.Find(found.UserId) is not null ? found.Id : null,
            cancellation);
    }

    /// <inheritdoc />
    public async Task<RunnerJobs> Poll(string runnerId, string appUrl, PollJobs request, CancellationToken cancellation = default)
    {
        int engineCount = 0;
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

                runner.IsIsolationReady = request.IsIsolationReady;
                runner.IsolationProblem = request.IsolationProblem;
                if (request.MachineId.Length is > 0 and <= 100)
                {
                    runner.MachineId = request.MachineId;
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

        using IDisposable polling = link.Polling(runnerId);
        DateTimeOffset until = time.GetUtcNow() + pollWait;
        while (true)
        {
            // Asked before looking, so that what is queued meanwhile wakes this.
            Task signalled = link.Signalled(runnerId);
            (List<RunnerJob> found, bool isRemoved, engineCount) = await store.Run(
                () => store.Global.Runners.Find(runnerId) is { IsRemoved: false } runner
                    ? (Deliver(runner), false, store.Global.Engines.Count(engine => engine.ComputerId == runnerId))
                    : (new List<RunnerJob>(), true, 0),
                cancellation);
            IReadOnlyList<RunnerQuery> asked = asks.Take(runnerId);
            TimeSpan left = until - time.GetUtcNow();

            // A removed runner is told so by its next poll, and one whose engines are gone or new at once, for the machine they run in.
            if (found.Count > 0 || asked.Count > 0 || isRemoved || left <= TimeSpan.Zero || (request.Engines is { } known && known != engineCount))
            {
                return Answer(found, asked, false);
            }

            await Task.WhenAny(signalled, Task.Delay(left, time, cancellation));
            cancellation.ThrowIfCancellationRequested();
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
                if (!actions.MayRun(suite, product, run.UserId) || !SeesSources(suite, run.UserId, suite.Lines.Find(run.LineId)!))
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
        (SuiteRef suite, List<TreeSource> sources, PinChange? pin, PrepareUpdate? update) = await store.Run(() => Sources(runner, jobId), cancellation);

        // The work is taken in on the commit the change starts from, so those are the files it is done on.
        if (pin is not null)
        {
            await updates.Settle(pin.ChangeId, cancellation);
            await worker.Send(pin, cancellation);
        }

        // An update is worked on from the merge of the line into the change, conflicts and all.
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

        return new() { Files = [.. listing.Files.Select(file => file.File)], Prompt = prompt };
    }

    /// <inheritdoc />
    public async Task<(Stream Content, long Size)?> Blob(string runner, string jobId, string sha256, CancellationToken cancellation = default)
    {
        if (!staged.TryGetValue(jobId, out Staged? stage) || stage.Runner != runner || !stage.Blobs.TryGetValue(sha256, out StoredSource? file))
        {
            return null;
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
        if (!Paths.IsSafe(name))
        {
            throw new DevException("That is not a path of the product.");
        }

        SuiteRef suite = await store.Run(
            () => Work(runner, jobId) is { } found ? found.Suite.Ref : throw DevException.Missing("The job"),
            cancellation);
        string target = Path.Combine(Stage(runner, jobId, suite).Folder, "work", name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using FileStream file = File.Create(target);
        await content.CopyToAsync(file, cancellation);
    }

    /// <inheritdoc />
    public Task Report(string runner, ReportJob request, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                if (Work(runner, request.JobId) is { } work)
                {
                    (SuiteState suite, JobData job, ChangeData change) = work;
                    job.IsStarted = true;
                    if (!string.IsNullOrWhiteSpace(request.Activity) && change.JobId == job.Id)
                    {
                        job.Activity = request.Activity;
                        machine.Touch(change, null);
                    }

                    if (!string.IsNullOrWhiteSpace(request.Status) && change.JobId == job.Id)
                    {
                        job.Activity = request.Status;
                        change.Thread.Add(new()
                        {
                            Id = Ids.New(),
                            Kind = ThreadEntryKind.Status,
                            Text = request.Status,
                            Time = time.GetUtcNow(),
                            EngineName = engines.Find(suite, job.EngineId)?.Name,
                        });
                        machine.Touch(change, null);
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
                        actions.Handle(ticketed.Suite, ticketed.Run, new() { Number = 0, JobId = request.JobId, Kind = WorkerEventKind.Output, Text = request.Output });
                    }
                }
            },
            cancellation);

    /// <inheritdoc />
    public async Task Finish(string runner, FinishJob request, CancellationToken cancellation = default)
    {
        (ApplyWork? apply, bool isUpdate) = await store.Run(() => Result(runner, request), cancellation);
        CheckpointResult? applied = null;
        string? problem = null;
        if (apply is not null)
        {
            try
            {
                Directory.CreateDirectory(apply.Folder);
                applied = isUpdate ? await worker.Send(new ApplyUpdate { Work = apply }, cancellation) : await worker.Send(apply, cancellation);
            }
            catch (DevException exception)
            {
                problem = $"The work could not be taken in: {exception.Message}";
            }
        }

        await store.Run(() => Conclude(runner, request, applied, problem), cancellation);
        if (staged.TryRemove(request.JobId, out Staged? stage))
        {
            Paths.Delete(stage.Folder);
        }
    }

    /// <inheritdoc />
    public void Sweep(SuiteState suite)
    {
        bool IsAlive(string jobId) => suite.Jobs.Find(jobId) is not null || suite.Runs.Find(jobId) is { State: RunState.Waiting or RunState.Running };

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
        FailLost(runner, [], true);
        foreach (EngineData engine in store.Global.Engines.Where(engine => engine.ComputerId == runnerId).ToList())
        {
            local.Delete(engine);
        }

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

    private RunnerData Registration(string runnerId)
        => store.Global.Runners.Find(runnerId) ?? throw new DevException("The runner was unregistered.", 403);

    private (SuiteState Suite, JobData Job, ChangeData Change)? Work(string runner, string jobId)
        => store.Global.Runners.Find(runner)?.Taken.FirstOrDefault(taken => taken.JobId == jobId) is { } taken
            && store.Suite(taken.SuiteId) is { } suite
            && suite.Jobs.Find(jobId) is { Delivered: not null } job && job.ComputerId == runner
            && suite.Changes.Find(job.ChangeId) is { } change
                ? (suite, job, change)
                : null;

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

    private List<RunnerJob> Deliver(RunnerData runner)
    {
        List<RunnerJob> found = [];
        foreach (ControlData control in store.Global.Controls.Where(control => control.ComputerId == runner.Id).OrderBy(control => control.Order).ToList())
        {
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

            if (suite.Changes.Find(job.ChangeId) is not { } change)
            {
                suite.Jobs.Remove(job.Id);
                continue;
            }

            if (!SeesSources(suite, runner.UserId, briefs.LineOf(suite, change)))
            {
                machine.Failed(suite, job, "The engine's owner may no longer see the files.");
                continue;
            }

            found.Add(jobs.ForRunner(suite, change, job));
            job.Delivered = time.GetUtcNow();
            job.IsSent = true;
            job.Activity = "Working";
            runner.Taken.Add(new() { SuiteId = suite.Id, JobId = job.Id });
        }

        return found;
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
                machine.Failed(suite!, job, all ? "The runner was unregistered." : "The runner stopped before the work ended.");
            }
        }
    }

    private (SuiteRef Suite, List<TreeSource> Sources, PinChange? Pin, PrepareUpdate? Update) Sources(string runner, string jobId)
    {
        string userId;
        SuiteState suite;
        ProductData product;
        LineData line;
        TreeRef tree;
        IReadOnlyList<ProductSource> uses;
        PinChange? pin = null;
        PrepareUpdate? update = null;
        if (Work(runner, jobId) is { } work)
        {
            userId = Registration(runner).UserId;
            suite = work.Suite;
            product = suite.Products.Find(work.Change.ProductId)!;
            line = briefs.LineOf(suite, work.Change);
            tree = new() { ProductId = product.Id, ChangeId = work.Change.Id, LineId = line.Id };
            uses = briefs.Uses(suite, line);
            pin = new() { Suite = suite.Ref, ProductId = product.Id, LineId = line.Id, ChangeId = work.Change.Id };
            if (work.Job.Kind == JobKind.Update)
            {
                update = new()
                {
                    Suite = suite.Ref,
                    ChangeId = work.Change.Id,
                    Product = briefs.Source(suite, line),
                    Prompt = work.Job.Prompt ?? "",
                    Title = work.Change.Title,
                    Credits = people.Contributors(work.Change.CreditIds.Append(work.Job.UserId)),
                };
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
            uses = release is null
                ? briefs.Uses(suite, line)
                : [.. release.BuiltAgainst.Select(suite.Releases.Find).OfType<ReleaseData>().Select(used => new ProductSource
                {
                    ProductId = used.ProductId,
                    Name = suite.Products.Find(used.ProductId)!.FolderName,
                    LineId = used.LineId,
                    Commit = used.Commit,
                })];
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
        ], pin, update);
    }

    // Only work and updates commit, only in the product worked on; an update is taken whole or not at all.
    private (ApplyWork? Apply, bool IsUpdate) Result(string runner, FinishJob request)
    {
        if (Work(runner, request.JobId) is not { } work || work.Change.JobId != work.Job.Id
            || (work.Job.Kind != JobKind.Work && (work.Job.Kind != JobKind.Update || !request.Success || request.Paused)))
        {
            return (null, false);
        }

        (SuiteState suite, JobData job, ChangeData change) = work;
        LineData line = briefs.LineOf(suite, change);
        ProductData product = suite.Products.Find(change.ProductId)!;
        List<SourceFile> changed = [.. request.Changed.Where(file => file.Product == product.FolderName)];
        List<string> deleted = [.. request.Deleted];
        if (changed.Any(file => !Paths.IsSafe(file.Path)) || deleted.Any(path => !Paths.IsSafe(path)))
        {
            throw new DevException("That is not a path of the product.");
        }

        ApplyWork apply = new()
        {
            Suite = suite.Ref,
            ChangeId = change.Id,
            Product = briefs.Source(suite, line),
            Folder = Path.Combine(Stage(runner, job.Id, suite.Ref).Folder, "work"),
            Changed = changed,
            Deleted = deleted,
            Title = change.Title,
            Credits = people.Contributors(change.CreditIds.Append(job.UserId)),
        };
        return (apply, job.Kind == JobKind.Update);
    }

    private void Conclude(string runner, FinishJob request, CheckpointResult? applied, string? problem)
    {
        if (Ticketed(runner, request.JobId) is { Run.Delivered: not null } found)
        {
            (SuiteState owner, RunData run) = found;
            if (request.OutputFiles.Count > 0)
            {
                actions.Handle(owner, run, new() { Number = 0, JobId = run.Id, Kind = WorkerEventKind.Output, Text = $"\nSaved to your downloads folder: {string.Join(", ", request.OutputFiles)}\n" });
            }

            actions.Finish(owner, run, request.Success, request.Success ? null : request.Error ?? "The run failed.");
            return;
        }

        if (Work(runner, request.JobId) is not { } work)
        {
            return;
        }

        (SuiteState suite, JobData job, ChangeData change) = work;
        Registration(runner).Taken.RemoveAll(taken => taken.JobId == job.Id);
        job.IsStarted = !request.IsUnprompted;
        EngineData? engine = engines.Find(suite, job.EngineId);
        if (engine is not null && (request.Tokens > 0 || request.Windows.Count > 0))
        {
            limits.Record(engine, request.Tokens, request.Windows);
        }

        if (job.Kind == JobKind.Work && !request.IsUnprompted)
        {
            change.SessionEngineIds.Add(job.EngineId ?? "");
        }

        change.HasCopy |= applied is not null;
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
                machine.LimitReached(suite, job, null);
            }

            machine.Altered(change, applied?.Commit);
            change.Commit = applied?.Commit ?? change.Commit;
            change.HasFiles = applied?.HasChanges ?? change.HasFiles;
        }
        else if (request.Success)
        {
            machine.Completed(suite, job, request.Summary ?? "", applied?.Commit, applied?.HasChanges ?? change.HasFiles);
        }
        else
        {
            machine.Failed(suite, job, request.Error ?? "The runner reports a failure.");
        }

        if (engine is not null && limits.IsOver(engine))
        {
            // A local engine's usage counts over every suite it is in.
            foreach (SuiteState other in store.Suites.Where(other => other.Data.LocalEngines.ContainsKey(engine.Id)).ToList())
            {
                machine.PauseOverLimit(other, engine);
            }
        }
    }

    private Staged Stage(string runner, string jobId, SuiteRef suite)
    {
        Staged stage = staged.GetOrAdd(jobId, _ => new() { Runner = runner, Suite = suite, Folder = Path.Combine(suite.Location, "runner", jobId) });
        return stage.Runner == runner ? stage : throw DevException.Missing("The job");
    }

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
