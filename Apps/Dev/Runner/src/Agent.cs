namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Keeps one idle connection to Dev for each registration, answers Dev's pages on this computer, and carries out what
/// either asks.
/// </summary>
internal interface IAgent : ILocalDesk
{
    /// <summary>Serves until cancelled, or until another version takes over.</summary>
    /// <param name="cancellation">Ends it, stopping what runs.</param>
    /// <returns>Once nothing runs any more.</returns>
    Task Run(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="configs">The setup.</param>
/// <param name="clients">Makes the client that signs in with a token.</param>
/// <param name="copies">The copies jobs run in.</param>
/// <param name="browser">Shows what runs left in them.</param>
/// <param name="repositories">The products actions are run from.</param>
/// <param name="contents">The files release scripts handed back.</param>
/// <param name="git">The git of this computer.</param>
/// <param name="actions">Runs actions.</param>
/// <param name="work">Runs AI work.</param>
/// <param name="scripts">Runs the scripts of releases.</param>
/// <param name="asks">Has engines write what alters no file.</param>
/// <param name="engines">Answers about engines.</param>
/// <param name="isolation">Says whether engines can run.</param>
/// <param name="keeper">Has the virtual machine there while it is needed.</param>
/// <param name="layout">Drops what an earlier version kept.</param>
/// <param name="worker">The local worker.</param>
/// <param name="updater">Replaces the runner.</param>
/// <param name="autostart">Has the runner start with the computer.</param>
/// <param name="server">Listens for Dev's pages.</param>
/// <param name="address">Where Dev is.</param>
/// <param name="log">Says what goes wrong.</param>
internal sealed class Agent(RunnerPaths paths, IConfigStore configs, Func<string, IDevClient> clients, ICopyStore copies, ICopyBrowser browser, IRepositories repositories, IContentStore contents, IGitTool git, IActionRunner actions, IWorkRunner work, IScriptRunner scripts, IAskRunner asks, IEngineDesk engines, IIsolationState isolation, IIsolationKeeper keeper, ILayoutUpgrade layout, ILocalWorker worker, IUpdater updater, IAutostart autostart, ILocalServer server, IDevAddress address, TextWriter log) : IAgent
{
    private readonly TimeSpan firstRetry = TimeSpan.FromSeconds(10);

    private readonly TimeSpan longestRetry = TimeSpan.FromSeconds(30);

    // A page asking how the runner is does not wait long for a check of isolation.
    private readonly TimeSpan statusWait = TimeSpan.FromSeconds(2);

    private readonly TimeSpan firstTidy = TimeSpan.FromMinutes(10);

    private readonly TimeSpan tidyEvery = TimeSpan.FromHours(6);

    private readonly string platform = OperatingSystem.IsWindows() ? "windows" : "linux";

    private readonly ConcurrentDictionary<string, (CancellationTokenSource Cancel, Task Work)> active = new();

    private readonly ConcurrentBag<IDevClient> opened = [];
    private readonly ConcurrentDictionary<string, (CancellationTokenSource Cancel, Task Loop)> loops = new();

    private readonly ConcurrentDictionary<Task, bool> aside = new();

    private readonly CancellationTokenSource stopping = new();

    // The engines and image engines Dev last said each registration has.
    private readonly ConcurrentDictionary<string, IReadOnlyList<RunnerAccount>> accounts = new();

    // How many engines Dev last said each registration has.
    private readonly ConcurrentDictionary<string, int> engineCounts = new();

    private bool isLingerTried;

    // What an administrator of this computer is to run for the runner to go on while its user is signed out.
    private string? startup;

    // Replaced whenever what a poll says has changed, so that the waiting ones say it anew.
    private CancellationTokenSource changed = new();

    /// <inheritdoc />
    public async Task Run(CancellationToken cancellation = default)
    {
        using CancellationTokenRegistration stop = cancellation.Register(stopping.Cancel);
        RunnerConfig config = await configs.Read(cancellation) ?? throw new IOException("This runner is not installed.");
        await layout.SetAside(cancellation);
        await using IAsyncDisposable? listening = await server.Start(this, cancellation);
        foreach (Registration registration in config.Registrations)
        {
            Begin(registration);
        }

        // One registered nowhere is told nothing, so asks where Dev is as it starts.
        Track(address.Ask(stopping.Token));
        Track(Isolate(stopping.Token));
        Track(Tidy(stopping.Token));
        Track(CheckGit(stopping.Token));
        await Task.Delay(Timeout.InfiniteTimeSpan, stopping.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        foreach (IDevClient held in opened)
        {
            held.Release();
        }

        foreach ((CancellationTokenSource cancel, _) in active.Values.Concat(loops.Values))
        {
            await cancel.CancelAsync();
        }

        await Task.WhenAll([.. active.Values.Select(job => job.Work), .. loops.Values.Select(loop => loop.Loop), .. aside.Keys]).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <inheritdoc />
    public async Task<LocalStatus> Status(GetLocalStatus request, CancellationToken cancellation = default)
    {
        RunnerConfig config = await configs.Read(cancellation) ?? throw new IOException("This runner is not installed.");
        Task<IsolationReport> check = isolation.Current(stopping.Token);
        IsolationReport report = await Task.WhenAny(check, Task.Delay(statusWait, cancellation)) == check ? await check : new() { Problem = "This computer is still being checked." };
        if (request.Version.Length > 0 && request.Version != updater.Version && config.Url.Length > 0)
        {
            Track(UpdateFromPage(config, request.Version));
        }

        if (startup is not null)
        {
            startup = await autostart.Linger(cancellation);
        }

        return new()
        {
            StartupCommand = startup,
            Version = updater.Version,
            MachineId = config.MachineId,
            Name = Environment.MachineName,
            Platform = platform,
            Registrations = [.. config.Registrations.Select(registration => registration.Id)],
            IsIsolationReady = report.IsReady,
            IsolationProblem = report.Problem,
            ManualCommand = report.ManualCommand,
            IsPreparing = report.IsPreparing,
            IsBusy = !active.IsEmpty,
            Machine = await Machine(cancellation),
            Limits = config.Limits,
            IsIsolationNeeded = engineCounts.Values.Any(count => count > 0),
        };
    }

    /// <inheritdoc />
    public Task<LocalListing> Files(GetLocalFiles request, CancellationToken cancellation = default)
        => browser.List(request, cancellation);

    /// <inheritdoc />
    public Task<FileContent> ReadFile(GetLocalFile request, CancellationToken cancellation = default)
        => browser.Read(request, cancellation);

    /// <inheritdoc />
    public Task<LocalSaved> SaveFile(LocalSaveFile request, CancellationToken cancellation = default)
        => browser.Save(request, cancellation);

    /// <inheritdoc />
    public async Task<Done> Limit(LocalSetLimits request, CancellationToken cancellation = default)
    {
        RunnerLimits limits = request.Limits;
        if (OperatingSystem.IsWindows() || limits.Cpus is < 0 or > 1024 || limits.MemoryGb is < 0 or > 4096 || limits.DiskGb is < 0 or > 100_000)
        {
            throw new InvalidOperationException("Those limits cannot be set.");
        }

        await worker.Send(new Configure { Settings = new() { VmCpus = limits.Cpus, VmMemoryGb = limits.MemoryGb, SuiteDiskGb = limits.DiskGb } }, cancellation);
        await configs.Change(saved => saved! with { Limits = limits }, cancellation);
        return new();
    }

    /// <inheritdoc />
    public async Task<LocalUse> Use(CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            return new();
        }

        // What each registration keeps of a suite is a folder of its own.
        List<SuiteRef> suites =
        [
            .. (Directory.Exists(paths.Suites) ? Directory.GetDirectories(paths.Suites) : [])
                .SelectMany(Directory.GetDirectories)
                .Select(folder => new SuiteRef { Id = Path.GetFileName(folder), Location = folder }),
        ];
        return await worker.Send(new GetInUse { Suites = suites }, cancellation);
    }

    /// <inheritdoc />
    public async Task<IdResult> Register(LocalRegister request, CancellationToken cancellation = default)
    {
        RunnerConfig config = await configs.Read(cancellation) ?? throw new IOException("This runner is not installed.");
        IsolationReport report = await isolation.Current(cancellation);
        PairResult paired = await Open(string.Empty).Send(
            new PairRunner
            {
                Code = request.Code,
                MachineId = config.MachineId,
                ComputerName = Environment.MachineName,
                Platform = platform,
                IsIsolationReady = report.IsReady,
                IsolationProblem = report.Problem,
            },
            cancellation);
        Registration added = new() { Id = paired.ComputerId, Token = paired.Token };

        // Kept at once: Dev has it now whether or not the page still waits.
        await configs.Change(saved => saved! with { Registrations = [.. saved.Registrations.Where(registration => registration.Id != added.Id), added] }, CancellationToken.None);
        Begin(added);
        return new() { Id = added.Id };
    }

    /// <inheritdoc />
    public async Task<Done> Start(LocalRun request, CancellationToken cancellation = default)
    {
        // The ticket signs in for this run alone, so a computer registered nowhere can run it.
        IDevClient client = Open(request.Ticket);
        RunnerJob job = await client.Send(new ClaimRun { RunId = request.RunId }, cancellation);
        Start(null, client, job);
        return new();
    }

    /// <inheritdoc />
    public async Task<Done> Stop(LocalStop request, CancellationToken cancellation = default)
    {
        if (active.TryGetValue(request.RunId, out (CancellationTokenSource Cancel, Task Work) running))
        {
            try
            {
                await running.Cancel.CancelAsync();
            }
            catch (ObjectDisposedException)
            {
                // It ended just now.
            }
        }

        return new();
    }

    /// <inheritdoc />
    public async Task<IsolationSetup> SetUp(CancellationToken cancellation = default)
    {
        IsolationSetup setup = await isolation.SetUp(cancellation);
        await TellAnew();
        return setup;
    }

    // Found or fetched ahead of the first run that needs it, which says what is wrong when it cannot be.
    private async Task CheckGit(CancellationToken cancellation = default)
    {
        try
        {
            await git.Find(cancellation);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} {exception.Message}");
        }
    }

    private async Task TellAnew()
    {
        CancellationTokenSource old = Interlocked.Exchange(ref changed, new());
        await old.CancelAsync();
    }

    private async Task Isolate(CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            RunnerConfig config = await configs.Read(cancellation) ?? throw new IOException("This runner is not installed.");
            bool isNeeded = engineCounts.Values.Any(count => count > 0);

            // Without having heard of every registration, one of them may have engines.
            if (!isNeeded && (!active.IsEmpty || config.Registrations.Any(registration => !engineCounts.ContainsKey(registration.Id))))
            {
                return;
            }

            if (await keeper.Follow(isNeeded, cancellation))
            {
                await TellAnew();
            }
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidOperationException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} Isolation could not be changed. {exception.Message}");
        }
    }

    // What was kept for a change that is merged or cancelled, or deleted.
    private async Task Drop(string registrationId, RunnerJob job, CancellationToken cancellation = default)
    {
        try
        {
            SuiteRef suite = paths.Suite(registrationId, job.SuiteId);
            if (OperatingSystem.IsWindows() || job.SessionKey is not { } change || !Directory.Exists(suite.Location))
            {
                return;
            }

            // A merge has a copy of its own beside the change's.
            foreach (string key in (string[])[change, $"{change}-merge"])
            {
                // A cancelled change may be taken up again, so its conversation stays.
                if (job.IsKeptForLater)
                {
                    await worker.Send(new FreeCopy { Suite = suite, ChangeId = key }, cancellation);
                }
                else
                {
                    // What the last merged change of a line built is where the next one starts.
                    string? kept = key == change && job.IsMerged ? job.LineId : null;
                    await worker.Send(new DeleteCopy { Suite = suite, ChangeId = key, KeepAs = kept }, cancellation);
                }
            }

            await worker.Send(new TidySuite { Suite = suite, Keep = new Dictionary<string, IReadOnlyList<string>>() }, cancellation);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} Not all kept for a change could be removed. {exception.Message}");
        }
    }

    // Everything kept of a suite that is gone.
    private async Task DropSuite(string registrationId, RunnerJob job, CancellationToken cancellation = default)
    {
        try
        {
            SuiteRef suite = paths.Suite(registrationId, job.SuiteId);
            if (!Directory.Exists(suite.Location))
            {
                return;
            }

            // The worker takes its environments down and removes what it keeps, which may not be the account's to delete.
            if (!OperatingSystem.IsWindows())
            {
                await worker.Send(new DeleteSuiteData { Suite = suite }, cancellation);
            }

            Directory.Delete(suite.Location, true);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} Not all kept for a suite could be removed. {exception.Message}");
        }
    }

    private async Task Forget(RunnerJob job, CancellationToken cancellation = default)
    {
        try
        {
            if (!OperatingSystem.IsWindows() && job.SessionKey is { } change && Directory.Exists(paths.Worker))
            {
                await worker.Send(new ForgetConversations { ChangeId = change }, cancellation);
                await worker.Send(new ForgetConversations { ChangeId = $"{change}-merge" }, cancellation);
            }
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} A conversation could not be removed. {exception.Message}");
        }
    }

    private async Task Answer(string registrationId, IDevClient client, RunnerQuery query, CancellationToken cancellation = default)
    {
        // Dev hears at once that an engine became ready, or that it is not.
        if (await engines.Answer(registrationId, client, query, cancellation))
        {
            await TellAnew();
        }
    }

    private async Task KeepRunning(CancellationToken cancellation = default)
    {
        try
        {
            startup = await autostart.Linger(cancellation);
        }
        catch (Exception exception) when (exception is IOException or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} {exception.Message}");
        }
    }

    private async Task<MachineInfo?> Machine(CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            return await worker.Send(new GetMachine(), cancellation);
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private void Begin(Registration registration)
    {
        if (loops.TryRemove(registration.Id, out (CancellationTokenSource Cancel, Task Loop) old))
        {
            old.Cancel.Cancel();
        }

        CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
        loops[registration.Id] = (cancel, Task.Run(() => Serve(registration, cancel.Token), CancellationToken.None));
    }

    // One registration's connection: Dev holds each poll open until there is something to say.
    private IDevClient Open(string token)
    {
        IDevClient client = clients(token);
        opened.Add(client);
        return client;
    }

    private async Task Serve(Registration registration, CancellationToken cancellation)
    {
        string at = address.Url;
        IDevClient client = Open(registration.Token);
        TimeSpan wait = firstRetry;
        while (!cancellation.IsCancellationRequested)
        {
            CancellationToken news = changed.Token;
            if (at != address.Url)
            {
                at = address.Url;
                client = Open(registration.Token);
            }

            try
            {
                RunnerConfig config = await configs.Read(cancellation) ?? throw new IOException("This runner is not installed.");
                IsolationReport report = await isolation.Current(cancellation);
                EngineReadiness? readiness = accounts.TryGetValue(registration.Id, out IReadOnlyList<RunnerAccount>? had) ? await engines.Check(registration.Id, had, cancellation) : null;
                using CancellationTokenSource poll = CancellationTokenSource.CreateLinkedTokenSource(cancellation, news);
                RunnerJobs answer = await client.Send(
                    new PollJobs
                    {
                        MachineId = config.MachineId,
                        IsIsolationReady = report.IsReady,
                        IsolationProblem = report.Problem,
                        Version = updater.Version,
                        ActiveJobIds = [.. active.Keys],
                        Engines = engineCounts.GetValueOrDefault(registration.Id, -1),
                        Unready = readiness?.Unready,
                        Outdated = readiness?.Outdated ?? [],
                        Startable = readiness?.Startable ?? [],
                    },
                    poll.Token);
                wait = firstRetry;
                if (answer.IsUnregistered)
                {
                    await Unregister(registration, cancellation);
                    Track(Isolate(stopping.Token));
                    return;
                }

                await address.Follow(answer.Url, cancellation);
                engineCounts[registration.Id] = answer.Engines;
                accounts[registration.Id] = answer.Accounts;
                Track(Isolate(stopping.Token));
                if (answer.Accounts.Count > 0 && !isLingerTried)
                {
                    isLingerTried = true;
                    Track(KeepRunning(stopping.Token));
                }

                foreach (RunnerJob job in answer.Jobs)
                {
                    await Take(registration.Id, client, job, cancellation);
                }

                foreach (RunnerQuery query in answer.Queries)
                {
                    Track(Task.Run(() => Answer(registration.Id, client, query, stopping.Token), CancellationToken.None));
                }

                if (active.IsEmpty && await updater.Update(answer.Version, answer.DownloadUrl, cancellation))
                {
                    await stopping.CancelAsync();
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested || news.IsCancellationRequested)
            {
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException or JsonException or InvalidDataException)
            {
                log.WriteLine($"{DateTimeOffset.Now:u} {exception.Message}");
                await Task.Delay(wait, cancellation).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                wait = wait * 2 < longestRetry ? wait * 2 : longestRetry;
            }
        }
    }

    // What goes unused is removed even where nothing is merged or cancelled to set it off.
    private async Task Tidy(CancellationToken cancellation = default)
    {
        TimeSpan wait = firstTidy;
        while (!cancellation.IsCancellationRequested)
        {
            await Task.Delay(wait, cancellation).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            wait = tidyEvery;
            try
            {
                layout.Delete();
                copies.Tidy();
                contents.Tidy();
                await repositories.Tidy(cancellation);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or OperationCanceledException)
            {
                log.WriteLine($"{DateTimeOffset.Now:u} What goes unused could not be removed. {exception.Message}");
            }

            if (OperatingSystem.IsWindows())
            {
                continue;
            }

            // Only where there are engines is there a machine, and tidying must not make one.
            foreach (string registrationId in engineCounts.Where(count => count.Value > 0).Select(count => count.Key).ToList())
            {
                string suites = Path.Combine(paths.Suites, registrationId);
                foreach (string folder in Directory.Exists(suites) ? Directory.GetDirectories(suites) : [])
                {
                    if (cancellation.IsCancellationRequested)
                    {
                        return;
                    }

                    try
                    {
                        SuiteRef suite = new() { Id = Path.GetFileName(folder), Location = folder };
                        await worker.Send(new TidySuite { Suite = suite, Keep = new Dictionary<string, IReadOnlyList<string>>() }, cancellation);
                    }
                    catch (Exception exception) when (exception is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or OperationCanceledException)
                    {
                        log.WriteLine($"{DateTimeOffset.Now:u} What goes unused could not be removed. {exception.Message}");
                    }
                }
            }
        }
    }

    // Dev says the account no longer has this runner: what was kept for it goes.
    private async Task Unregister(Registration registration, CancellationToken cancellation = default)
    {
        await configs.Change(config => config! with { Registrations = [.. config.Registrations.Where(kept => kept.Id != registration.Id)] }, cancellation);
        await Discard(() => engines.ForgetAll(registration.Id, cancellation));
        await Discard(() =>
        {
            string suites = paths.Within(paths.Suites, registration.Id);
            if (Directory.Exists(suites))
            {
                Directory.Delete(suites, true);
            }

            return Task.CompletedTask;
        });
        engineCounts.TryRemove(registration.Id, out _);
        accounts.TryRemove(registration.Id, out _);
        loops.TryRemove(registration.Id, out _);
    }

    private async Task Discard(Func<Task> delete)
    {
        try
        {
            await delete();
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or UnauthorizedAccessException or InvalidDataException)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} Not all kept for the registration could be removed. {exception.Message}");
        }
    }

    private async Task Take(string registrationId, IDevClient client, RunnerJob job, CancellationToken cancellation = default)
    {
        try
        {
            switch (job.Kind)
            {
                case RunnerJobKind.Pause or RunnerJobKind.Stop or RunnerJobKind.Send:
                    await work.Control(client, job, cancellation);
                    break;
                case RunnerJobKind.Cancel:
                    if (job.TargetJobId is { } target && active.TryGetValue(target, out (CancellationTokenSource Cancel, Task Work) running))
                    {
                        await running.Cancel.CancelAsync();
                    }

                    break;
                case RunnerJobKind.Forget:
                    await engines.Forget(registrationId, job, cancellation);
                    break;
                case RunnerJobKind.Drop:
                    Track(Task.Run(() => Drop(registrationId, job, stopping.Token), CancellationToken.None));
                    break;
                case RunnerJobKind.Install:
                    await engines.Install(job, cancellation);
                    break;
                case RunnerJobKind.DropSuite:
                    Track(Task.Run(() => DropSuite(registrationId, job, stopping.Token), CancellationToken.None));
                    break;
                case RunnerJobKind.ForgetConversations:
                    Track(Task.Run(() => Forget(job, stopping.Token), CancellationToken.None));
                    break;
                default:
                    Start(registrationId, client, job);
                    break;
            }
        }
        catch (Exception exception) when (exception is IOException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            // The others that came with it are still to be taken.
            log.WriteLine($"{DateTimeOffset.Now:u} {job.Kind} failed. {exception.Message}");
        }
    }

    private void Start(string? registrationId, IDevClient client, RunnerJob job)
    {
        CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
        TaskCompletionSource listed = new();
        active[job.Id] = (cancel, Task.Run(
            async () =>
            {
                await listed.Task;
                await Carry(registrationId, client, job, cancel);
            },
            CancellationToken.None));
        listed.SetResult();
    }

    private async Task Carry(string? registrationId, IDevClient client, RunnerJob job, CancellationTokenSource cancel)
    {
        try
        {
            // On Dev's own computer files come straight from it, not by way of its public address.
            if (job.DirectPort is { } port && job.DirectHost is { } host)
            {
                await client.Connect(port, host, registrationId ?? $"run.{job.SuiteId}.{job.Id}", cancel.Token);
            }

            if (job.Kind == RunnerJobKind.Action)
            {
                await actions.Run(client, job, cancel.Token);
            }
            else if (job.Kind == RunnerJobKind.Script)
            {
                await scripts.Run(registrationId ?? throw new InvalidDataException("Only a registration runs release scripts."), client, job, cancel.Token);
            }
            else if (job.Kind is RunnerJobKind.Ask or RunnerJobKind.Chat)
            {
                await Doubt(await asks.Run(registrationId ?? throw new InvalidDataException("Only a registration has AI work."), client, job, cancel.Token));
            }
            else
            {
                string registration = registrationId ?? throw new InvalidDataException("Only a registration has AI work.");
                await Doubt(await work.Run(registration, client, job, cancel.Token));
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception) when (cancel.IsCancellationRequested)
        {
            // What is stopped, as with the runner itself, has not failed: Dev hands it out again.
            log.WriteLine($"{DateTimeOffset.Now:u} Job {job.Id} was stopped. {exception.Message}");
        }
        catch (Exception exception)
        {
            // Whatever goes wrong with one job is that job's result, not the end of the runner.
            log.WriteLine($"{DateTimeOffset.Now:u} Job {job.Id} failed. {exception}");
            try
            {
                await client.Send(new FinishJob { JobId = job.Id, Success = false, Error = exception.Message, IsUnprompted = true }, CancellationToken.None);
            }
            catch (HttpRequestException)
            {
            }
        }
        finally
        {
            active.TryRemove(job.Id, out _);
            cancel.Dispose();
        }
    }

    private async Task Doubt(bool isUsable)
    {
        if (!isUsable)
        {
            engines.Doubt();
            await TellAnew();
        }
    }

    // An unregistered runner has no connection, so a page is how it hears of a newer version.
    private async Task UpdateFromPage(RunnerConfig config, string version)
    {
        try
        {
            if (active.IsEmpty && await updater.Update(version, $"{config.Url.TrimEnd('/')}/{DevRoutes.RunnerDownload}{platform}", stopping.Token))
            {
                await stopping.CancelAsync();
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException or InvalidDataException)
        {
            log.WriteLine($"{DateTimeOffset.Now:u} The update failed. {exception.Message}");
        }
    }

    private void Track(Task task)
    {
        aside[task] = true;
        _ = task.ContinueWith(done => aside.TryRemove(done, out _), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
