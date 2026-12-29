namespace Markwardt.Portal.Dev;

/// <summary>What runners ask of Dev. Each may only fetch what its user may see and send back the results of its own jobs.</summary>
internal interface IRunnerService
{
    /// <summary>Signs a runner in with a pairing code.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<PairResult> Pair(PairRunner request, CancellationToken cancellation = default);

    /// <summary>The computer a token signs in, if its user still has an account.</summary>
    /// <param name="token">The token.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>Its id, or null.</returns>
    Task<string?> Authenticate(string token, CancellationToken cancellation = default);

    /// <summary>Waits for jobs for a computer.</summary>
    /// <param name="computerId">The computer.</param>
    /// <param name="appUrl">Dev's address.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<RunnerJobs> Poll(string computerId, string appUrl, PollJobs request, CancellationToken cancellation = default);

    /// <summary>The files a job works on.</summary>
    /// <param name="computerId">The computer.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>The result.</returns>
    Task<SourceManifest> Manifest(string computerId, string jobId, CancellationToken cancellation = default);

    /// <summary>The file holding contents named in a job's manifest.</summary>
    /// <param name="computerId">The computer.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="sha256">The checksum.</param>
    /// <returns>Its path, or null.</returns>
    string? Blob(string computerId, string jobId, string sha256);

    /// <summary>Takes in a file a local engine altered.</summary>
    /// <param name="computerId">The computer.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="name">The name.</param>
    /// <param name="content">The contents.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Upload(string computerId, string jobId, string name, Stream content, CancellationToken cancellation = default);

    /// <summary>Takes in what a job says while it runs.</summary>
    /// <param name="computerId">The computer.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Report(string computerId, ReportJob request, CancellationToken cancellation = default);

    /// <summary>Ends a job.</summary>
    /// <param name="computerId">The computer.</param>
    /// <param name="request">The request.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>A task.</returns>
    Task Finish(string computerId, FinishJob request, CancellationToken cancellation = default);

    /// <summary>Forgets a computer and fails what it was doing.</summary>
    /// <param name="computerId">The computer.</param>
    /// <remarks>Only within <see cref="IStore.Run{T}" />.</remarks>
    void Remove(string computerId);
}

/// <inheritdoc />
internal sealed class RunnerService : IRunnerService
{
    private readonly TimeSpan pollWait = TimeSpan.FromSeconds(25);
    private readonly TimeSpan lostAfter = TimeSpan.FromMinutes(1);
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
    private readonly ILineRules lines;
    private readonly IWorkerClient worker;
    private readonly IComputerModels models;
    private readonly TimeProvider time;
    private readonly IFreeUpdates updates;

    /// <summary>Creates it.</summary>
    /// <param name="store">The state.</param>
    /// <param name="pairing">The pairing codes.</param>
    /// <param name="downloads">The runner packages.</param>
    /// <param name="people">The users.</param>
    /// <param name="access">The permissions.</param>
    /// <param name="briefs">What the AI is given.</param>
    /// <param name="jobs">The jobs.</param>
    /// <param name="actions">The runs.</param>
    /// <param name="machine">The change states.</param>
    /// <param name="limits">The engine limits.</param>
    /// <param name="lines">The line rules.</param>
    /// <param name="worker">The worker.</param>
    /// <param name="models">What computers are asked of their providers.</param>
    /// <param name="time">The clock.</param>
    /// <param name="updates">The updates that need no AI.</param>
    public RunnerService(IStore store, IPairing pairing, IRunnerDownloads downloads, IPeople people, IAccess access, IBriefs briefs, IJobs jobs, IActions actions, IChangeMachine machine, IEngineLimits limits, ILineRules lines, IWorkerClient worker, IComputerModels models, TimeProvider time, IFreeUpdates updates)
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
        this.lines = lines;
        this.worker = worker;
        this.models = models;
        this.time = time;
        this.updates = updates;
    }

    /// <inheritdoc />
    public async Task<PairResult> Pair(PairRunner request, CancellationToken cancellation = default)
    {
        string name = request.ComputerName.Trim();
        if (name.Length is 0 or > 80 || request.Platform is not ("linux" or "windows"))
        {
            throw new DevException("That computer is not described.");
        }

        string userId = pairing.Redeem(request.Code) ?? throw new DevException("The code is not right or has expired. Make a new one in Dev.", 403);
        string token = Ids.Secret();
        string id = Ids.New();
        await store.Run(() => store.Global.Computers.Add(new() { Id = id, UserId = userId, Name = name, Platform = request.Platform, TokenHash = Ids.Hash(token) }), cancellation);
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
        return await store.Run(
            () => store.Global.Computers.FirstOrDefault(computer => computer.TokenHash == hash) is { } computer && people.Find(computer.UserId) is not null ? computer.Id : null,
            cancellation);
    }

    /// <inheritdoc />
    public async Task<RunnerJobs> Poll(string computerId, string appUrl, PollJobs request, CancellationToken cancellation = default)
    {
        DateTimeOffset until = time.GetUtcNow() + pollWait;
        await store.Run(
            () =>
            {
                ComputerData computer = Computer(computerId);
                computer.LastSeen = time.GetUtcNow();
                computer.IsIsolationReady = request.IsIsolationReady;
                computer.IsolationProblem = request.IsolationProblem;
                FailLost(computerId, [.. request.ActiveJobIds]);
                Sweep();
            },
            cancellation);
        while (true)
        {
            long version = store.Version;
            (List<RunnerJob> found, string platform) = await store.Run(() => (Deliver(computerId), Computer(computerId).Platform), cancellation);
            string latest = downloads.Version(platform);
            IReadOnlyList<ModelQuery> asked = models.Take(computerId);

            if (found.Count > 0 || asked.Count > 0 || time.GetUtcNow() >= until)
            {
                return new()
                {
                    Jobs = found,
                    ModelQueries = asked,
                    Version = latest.Length > 0 ? latest : request.Version,
                    DownloadUrl = $"{appUrl.TrimEnd('/')}/{DevRoutes.RunnerDownload}{platform}",
                };
            }

            await store.Wait(version, TimeSpan.FromSeconds(1), cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<SourceManifest> Manifest(string computerId, string jobId, CancellationToken cancellation = default)
    {
        (SuiteRef suite, List<TreeSource> sources, PinChange? pin) = await store.Run(() => Sources(computerId, jobId), cancellation);

        // The work is taken in on the commit the change starts from, so those are the files it is done on.
        if (pin is not null)
        {
            await updates.Settle(pin.ChangeId, cancellation);
            await worker.Send(pin, cancellation);
        }

        Staged stage = Stage(computerId, jobId, suite);
        string folder = Path.Combine(stage.Folder, "source");
        Paths.Delete(folder);
        Directory.CreateDirectory(folder);
        SourceManifest manifest = await worker.Send(new ExportSources { Suite = suite, Sources = sources, Destination = folder }, cancellation);
        foreach (SourceFile file in manifest.Files)
        {
            stage.Blobs[file.Sha256] = Path.Combine(folder, file.Product, file.Path);
        }

        return manifest;
    }

    /// <inheritdoc />
    public string? Blob(string computerId, string jobId, string sha256)
        => staged.TryGetValue(jobId, out Staged? stage) && stage.ComputerId == computerId ? stage.Blobs.GetValueOrDefault(sha256) : null;

    /// <inheritdoc />
    public async Task Upload(string computerId, string jobId, string name, Stream content, CancellationToken cancellation = default)
    {
        if (!Paths.IsSafe(name))
        {
            throw new DevException("That is not a path of the product.");
        }

        SuiteRef suite = await store.Run(
            () => Work(computerId, jobId) is { } found ? found.Suite.Ref : throw DevException.Missing("The job"),
            cancellation);
        string target = Path.Combine(Stage(computerId, jobId, suite).Folder, "work", name);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using FileStream file = File.Create(target);
        await content.CopyToAsync(file, cancellation);
    }

    /// <inheritdoc />
    public Task Report(string computerId, ReportJob request, CancellationToken cancellation = default)
        => store.Run(
            () =>
            {
                if (Work(computerId, request.JobId) is { } work)
                {
                    (SuiteState suite, JobData job, ChangeData change) = work;
                    job.IsStarted = true;
                    if (!string.IsNullOrWhiteSpace(request.Status) && change.JobId == job.Id)
                    {
                        job.Activity = request.Status;
                        change.Thread.Add(new()
                        {
                            Id = Ids.New(),
                            Kind = ThreadEntryKind.Status,
                            Text = request.Status,
                            Time = time.GetUtcNow(),
                            EngineName = suite.Data.Engines.FirstOrDefault(engine => engine.Id == job.EngineId)?.Name,
                        });
                        machine.Touch(change, null);
                    }
                }
                else if (Run(computerId, request.JobId) is { } run && request.Output is not null)
                {
                    run.Run.State = RunState.Running;
                    actions.Handle(run.Suite, run.Run, new() { Number = 0, JobId = request.JobId, Kind = WorkerEventKind.Output, Text = request.Output });
                }
            },
            cancellation);

    /// <inheritdoc />
    public async Task Finish(string computerId, FinishJob request, CancellationToken cancellation = default)
    {
        ApplyWork? apply = await store.Run(() => Result(computerId, request), cancellation);
        CheckpointResult? applied = null;
        string? problem = null;
        if (apply is not null)
        {
            try
            {
                Directory.CreateDirectory(apply.Folder);
                applied = await worker.Send(apply, cancellation);
            }
            catch (DevException exception)
            {
                problem = $"The work could not be taken in: {exception.Message}";
            }
        }

        await store.Run(() => Conclude(computerId, request, applied, problem), cancellation);
        if (staged.TryRemove(request.JobId, out Staged? stage))
        {
            Paths.Delete(stage.Folder);
        }
    }

    /// <inheritdoc />
    public void Remove(string computerId)
    {
        FailLost(computerId, [], true);
        foreach (ControlData control in store.Global.Controls.Where(control => control.ComputerId == computerId).ToList())
        {
            store.Global.Controls.Remove(control.Id);
        }

        store.Global.Computers.Remove(computerId);
    }

    private ComputerData Computer(string computerId)
        => store.Global.Computers.Find(computerId) ?? throw new DevException("The computer was removed.", 403);

    private (SuiteState Suite, JobData Job, ChangeData Change)? Work(string computerId, string jobId)
    {
        foreach (SuiteState suite in store.Suites)
        {
            if (suite.Jobs.Find(jobId) is { Delivered: not null } job && job.ComputerId == computerId && suite.Changes.Find(job.ChangeId) is { } change)
            {
                return (suite, job, change);
            }
        }

        return null;
    }

    private (SuiteState Suite, RunData Run)? Run(string computerId, string jobId)
    {
        foreach (SuiteState suite in store.Suites)
        {
            if (suite.Runs.Find(jobId) is { Delivered: not null, State: RunState.Waiting or RunState.Running } run && run.ComputerId == computerId)
            {
                return (suite, run);
            }
        }

        return null;
    }

    private bool SeesSources(SuiteState suite, string userId, LineData line)
        => new[] { line.ProductId }.Concat(lines.Closure(suite, line).Select(used => used.ProductId))
            .All(productId => access.Has(suite.Data, userId, PermissionKeys.SeeFiles, suite.Products.Find(productId)));

    private List<RunnerJob> Deliver(string computerId)
    {
        ComputerData computer = Computer(computerId);
        List<RunnerJob> found = [];
        foreach (ControlData control in store.Global.Controls.Where(control => control.ComputerId == computerId).OrderBy(control => control.Order).ToList())
        {
            if (control.Job is not null)
            {
                found.Add(control.Job);
            }

            store.Global.Controls.Remove(control.Id);
        }

        foreach (SuiteState suite in store.Suites)
        {
            foreach (JobData job in suite.Jobs.Where(job => job.ComputerId == computerId && job.Delivered is null).OrderBy(job => job.Created).ToList())
            {
                if (suite.Changes.Find(job.ChangeId) is not { } change)
                {
                    suite.Jobs.Remove(job.Id);
                    continue;
                }

                if (!SeesSources(suite, computer.UserId, briefs.LineOf(suite, change)))
                {
                    machine.Failed(suite, job, "The engine's owner may no longer see the files.");
                    continue;
                }

                found.Add(jobs.ForRunner(suite, change, job));
                job.Delivered = time.GetUtcNow();
                job.IsSent = true;
                job.Activity = "Working";
            }

            foreach (RunData run in suite.Runs.Where(run => run.ComputerId == computerId && run.Delivered is null && run.State == RunState.Waiting).OrderBy(run => run.Time).ToList())
            {
                ProductData product = suite.Products.Find(run.ProductId)!;
                if (!actions.MayRun(suite, product, computer.UserId)
                    || !SeesSources(suite, computer.UserId, suite.Lines.Find(run.LineId)!))
                {
                    actions.Finish(suite, run, false, "You may no longer run it.");
                    continue;
                }

                found.Add(actions.ForRunner(suite, run));
                run.Delivered = time.GetUtcNow();
            }
        }

        return found;
    }

    // A job this computer took and no longer speaks of will never end by itself.
    private void FailLost(string computerId, HashSet<string> active, bool all = false)
    {
        DateTimeOffset before = time.GetUtcNow() - lostAfter;
        foreach (SuiteState suite in store.Suites)
        {
            foreach (JobData job in suite.Jobs.Where(job => job.ComputerId == computerId && !active.Contains(job.Id) && (all || job.Delivered < before)).ToList())
            {
                machine.Failed(suite, job, all ? "The computer was removed." : "The runner stopped before the work ended.");
            }

            foreach (RunData run in suite.Runs.Where(run => run.ComputerId == computerId && !active.Contains(run.Id) && run.State is RunState.Waiting or RunState.Running && (all || run.Delivered < before)).ToList())
            {
                actions.Finish(suite, run, false, all ? "The computer was removed." : "The runner stopped before the run ended.");
            }
        }
    }

    private (SuiteRef Suite, List<TreeSource> Sources, PinChange? Pin) Sources(string computerId, string jobId)
    {
        string userId = Computer(computerId).UserId;
        SuiteState suite;
        ProductData product;
        LineData line;
        TreeRef tree;
        IReadOnlyList<ProductSource> uses;
        PinChange? pin = null;
        if (Work(computerId, jobId) is { } work)
        {
            suite = work.Suite;
            product = suite.Products.Find(work.Change.ProductId)!;
            line = briefs.LineOf(suite, work.Change);
            tree = new() { ProductId = product.Id, ChangeId = work.Change.Id, LineId = line.Id };
            uses = briefs.Uses(suite, line);
            pin = new() { Suite = suite.Ref, ProductId = product.Id, LineId = line.Id, ChangeId = work.Change.Id };
        }
        else if (Run(computerId, jobId) is { } found)
        {
            suite = found.Suite;
            RunData run = found.Run;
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
        ], pin);
    }

    // What is to be committed of a job's result: only work, and only in the product that was worked on.
    private ApplyWork? Result(string computerId, FinishJob request)
    {
        if (Work(computerId, request.JobId) is not { } work || work.Job.Kind != JobKind.Work || work.Change.JobId != work.Job.Id)
        {
            return null;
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

        return new()
        {
            Suite = suite.Ref,
            ChangeId = change.Id,
            Product = briefs.Source(suite, line),
            Folder = Path.Combine(Stage(computerId, job.Id, suite.Ref).Folder, "work"),
            Changed = changed,
            Deleted = deleted,
            Title = change.Title,
            Credits = people.Contributors(change.CreditIds.Append(job.UserId)),
        };
    }

    private void Conclude(string computerId, FinishJob request, CheckpointResult? applied, string? problem)
    {
        if (Run(computerId, request.JobId) is { } found)
        {
            (SuiteState owner, RunData run) = found;
            if (request.OutputFiles.Count > 0)
            {
                actions.Handle(owner, run, new() { Number = 0, JobId = run.Id, Kind = WorkerEventKind.Output, Text = $"\nSaved to your downloads folder: {string.Join(", ", request.OutputFiles)}\n" });
            }

            actions.Finish(owner, run, request.Success, request.Success ? null : request.Error ?? "The run failed.");
            return;
        }

        if (Work(computerId, request.JobId) is not { } work)
        {
            return;
        }

        (SuiteState suite, JobData job, ChangeData change) = work;
        job.IsStarted = !request.IsUnprompted;
        if (suite.Data.Engines.FirstOrDefault(engine => engine.Id == job.EngineId) is { } used && request.Tokens > 0)
        {
            limits.Record(used, request.Tokens, []);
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

        if (suite.Data.Engines.FirstOrDefault(engine => engine.Id == job.EngineId) is { } engine && limits.IsOver(engine))
        {
            machine.PauseOverLimit(suite, engine);
        }
    }

    private Staged Stage(string computerId, string jobId, SuiteRef suite)
    {
        Staged stage = staged.GetOrAdd(jobId, _ => new() { ComputerId = computerId, Folder = Path.Combine(suite.Location, "runner", jobId) });
        return stage.ComputerId == computerId ? stage : throw DevException.Missing("The job");
    }

    // Staging folders of jobs that are gone are removed.
    private void Sweep()
    {
        HashSet<string> alive = [.. store.Suites.SelectMany(suite => suite.Jobs.Select(job => job.Id)
            .Concat(suite.Runs.Where(run => run.State is RunState.Waiting or RunState.Running).Select(run => run.Id)))];
        foreach (string jobId in staged.Keys.Where(id => !alive.Contains(id)).ToList())
        {
            if (staged.TryRemove(jobId, out Staged? stage))
            {
                store.Defer(_ =>
                {
                    Paths.Delete(stage.Folder);
                    return Task.CompletedTask;
                });
            }
        }
    }

    /// <summary>The files set aside for one job.</summary>
    private sealed record Staged
    {
        /// <summary>The computer whose job it is.</summary>
        public required string ComputerId { get; init; }

        /// <summary>Where they are.</summary>
        public required string Folder { get; init; }

        /// <summary>The file for each checksum in the manifest.</summary>
        public ConcurrentDictionary<string, string> Blobs { get; } = new();
    }
}
