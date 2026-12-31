namespace Markwardt.Portal;

/// <summary>
/// Runs the modules inside the portal.
/// </summary>
internal interface IModuleHost : IDisposable, IAccountHooks
{
    /// <summary>Starts a module and its worker, or starts it anew with its settings as they are now.</summary>
    /// <exception cref="PortalException">The module did not start.</exception>
    Task Start(AppRecord app, CancellationToken cancellation = default);

    /// <summary>Stops a module and its worker.</summary>
    Task Stop(string id, CancellationToken cancellation = default);

    /// <summary>Tells a running module that the version running is staying.</summary>
    Task Settle(string id, CancellationToken cancellation = default);

    /// <summary>Tells every running module that maintenance is about to start, so that it pauses its work.</summary>
    Task EnterMaintenance(CancellationToken cancellation = default);

    /// <summary>Asks something of the hooks of a running module.</summary>
    /// <returns>Whether it is running and all of it went through.</returns>
    Task<bool> Ask(string id, string what, Func<IPortalModuleHooks, Task> ask);

    /// <summary>Tells what a module is doing.</summary>
    AppState State(string id);

    /// <summary>Lets a running module answer a request.</summary>
    /// <returns>Whether the module is running and the request was handed to it.</returns>
    Task<bool> Handle(string id, HttpContext context, PortalIdentity identity);

    /// <summary>Tells every module that the portal is about to stop.</summary>
    void Stopping();

    /// <summary>Stops every module; a worker that can outlive the portal goes on.</summary>
    Task StopAll(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModuleHost : IModuleHost
{
    private readonly IModuleCatalog catalog;
    private readonly IModuleFiles files;
    private readonly IModuleLoader loader;
    private readonly IModulePortals portals;
    private readonly IModuleRequests requests;
    private readonly IAppStore apps;
    private readonly IAppFolders folders;
    private readonly ICrashLog crashes;
    private readonly IWorkerHost workers;
    private readonly IDeletionList deletions;
    private readonly IMaintenance maintenance;
    private readonly TimeSpan pausing = TimeSpan.FromMinutes(1);
    private readonly PortalInstallation installation;
    private readonly PortalConfig config;
    private readonly TimeProvider time;
    private readonly ILogger<ModuleHost> logger;
    private readonly ConcurrentDictionary<string, Running> running = new();
    private readonly ConcurrentDictionary<string, bool> failed = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ModuleHost" /> class.
    /// </summary>
    public ModuleHost(IModuleCatalog catalog, IModuleFiles files, IModuleLoader loader, IModulePortals portals, IModuleRequests requests, IAppStore apps, IAppFolders folders, ICrashLog crashes, IWorkerHost workers, IDeletionList deletions, IMaintenance maintenance, PortalInstallation installation, PortalConfig config, TimeProvider time, ILogger<ModuleHost> logger)
    {
        this.catalog = catalog;
        this.files = files;
        this.loader = loader;
        this.portals = portals;
        this.requests = requests;
        this.apps = apps;
        this.folders = folders;
        this.crashes = crashes;
        this.workers = workers;
        this.deletions = deletions;
        this.maintenance = maintenance;
        this.installation = installation;
        this.config = config;
        this.time = time;
        this.logger = logger;
        AppDomain.CurrentDomain.UnhandledException += Record;
    }

    /// <inheritdoc />
    public async Task Start(AppRecord app, CancellationToken cancellation = default)
    {
        await Halt(app.Id);
        Directory.CreateDirectory(folders.Data(app.Id));
        ModuleLog log = new(folders.Log(app.Id), time);
        try
        {
            // Before anything that may fail: a worker must not go on writing because its module did not start.
            if (maintenance.IsClosed)
            {
                await workers.Stop(app.Id, cancellation);
            }

            await crashes.Starting(app.Id, installation.Version, cancellation);

            // On another thread and with a limit, so that a module that hangs does not hang the portal.
            Running started = await Task.Run(() => Launch(app, log, cancellation), cancellation)
                .WaitAsync(TimeSpan.FromSeconds(config.StartTimeoutSeconds), cancellation);
            running[app.Id] = started;
            failed.TryRemove(app.Id, out _);
            log.Write("information", "Portal", $"Started with portal {installation.Version}.");
            await CatchUp(app.Id, started, cancellation);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            failed[app.Id] = true;
            log.Write("error", "Portal", $"Did not start with portal {installation.Version}.\n{exception}");
            logger.LogWarning(exception, "Module {Id} did not start.", app.Id);
            throw new PortalException(exception is TimeoutException ? $"It did not start within {config.StartTimeoutSeconds} seconds." : Describe(exception), exception);
        }
        finally
        {
            crashes.Started(app.Id);
        }
    }

    /// <inheritdoc />
    public async Task Stop(string id, CancellationToken cancellation = default)
    {
        await Halt(id);
        await workers.Stop(id, cancellation);
    }

    /// <inheritdoc />
    public async Task Settle(string id, CancellationToken cancellation = default)
    {
        if (!running.TryGetValue(id, out Running? instance))
        {
            return;
        }

        try
        {
            foreach (IPortalModuleHooks hooks in instance.Services.GetServices<IPortalModuleHooks>())
            {
                await hooks.Settled(cancellation);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            instance.Log.Write("error", "Portal", $"Settling failed.\n{exception}");
            logger.LogWarning("Module {Id} failed to settle: {Reason}", id, exception.Message);
        }
    }

    /// <inheritdoc />
    public async Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default)
    {
        // Modules in maintenance write nothing; they are told when it ends.
        if (maintenance.IsClosed)
        {
            return;
        }

        foreach ((string id, Running instance) in running)
        {
            if (!instance.TryEnter())
            {
                continue;
            }

            try
            {
                foreach (IPortalModuleHooks hooks in instance.Services.GetServices<IPortalModuleHooks>())
                {
                    await hooks.SetDisabled(userId, disabled, cancellation);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                instance.Log.Write("error", "Portal", $"{(disabled ? "Disabling" : "Enabling")} an account failed.\n{exception}");
                logger.LogWarning("Module {Id} failed to hear of a disabled or enabled account: {Reason}", id, exception.Message);
            }
            finally
            {
                instance.Leave();
            }
        }
    }

    /// <inheritdoc />
    public async Task EnterMaintenance(CancellationToken cancellation = default)
    {
        foreach ((string id, Running instance) in running)
        {
            try
            {
                await Ask(id, instance, "Entering maintenance", hooks => hooks.EnterMaintenance(cancellation)).WaitAsync(pausing, cancellation);
            }
            catch (TimeoutException)
            {
                logger.LogWarning("Module {Id} did not pause in time and is stopped as it is.", id);
            }
        }

        // One that cannot be stopped keeps maintenance from being on, since it could write to data that moves.
        foreach (BuiltInModule module in catalog.Modules)
        {
            await workers.Stop(module.Id, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<bool> Ask(string id, string what, Func<IPortalModuleHooks, Task> ask)
        => running.TryGetValue(id, out Running? instance) && await Ask(id, instance, what, ask);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> DeletionWarnings(string userId, CancellationToken cancellation = default)
    {
        List<string> warnings = [];
        foreach ((string id, Running instance) in running)
        {
            bool asked = await Ask(id, instance, "Warning of a deletion", async hooks => warnings.AddRange(await hooks.DeletionWarnings(userId, cancellation)));
            if (!asked)
            {
                warnings.Add($"{Name(id)} could not say what would be left behind.");
            }
        }

        return warnings;
    }

    /// <inheritdoc />
    public async Task ForgetDevices(string userId, CancellationToken cancellation = default)
    {
        foreach ((string id, Running instance) in running)
        {
            await Ask(id, instance, "Forgetting devices", hooks => hooks.ForgetDevices(userId, cancellation));
        }
    }

    /// <inheritdoc />
    public async Task CatchUp(CancellationToken cancellation = default)
    {
        foreach ((string id, Running instance) in running)
        {
            await CatchUp(id, instance, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Export(string userId, Func<string, Func<IPortalExport, Task>, Task> export, CancellationToken cancellation = default)
    {
        foreach ((string id, Running instance) in running)
        {
            // What is missing is said in the zip, rather than handing out one that only looks whole.
            bool written = await Ask(id, instance, "Exporting an account", hooks => export(id, to => hooks.Export(userId, to, cancellation)));
            if (!written)
            {
                await export(id, async to =>
                {
                    await using Stream note = await to.Create("export-failed.txt", cancellation);
                    await note.WriteAsync(Encoding.UTF8.GetBytes($"{Name(id)} could not add what it holds. Try again later, or ask an administrator.\n"), cancellation);
                });
            }
        }
    }

    /// <inheritdoc />
    public AppState State(string id)
        => running.ContainsKey(id) ? AppState.Running : failed.ContainsKey(id) ? AppState.Failed : AppState.Stopped;

    /// <inheritdoc />
    public async Task<bool> Handle(string id, HttpContext context, PortalIdentity identity)
    {
        if (!running.TryGetValue(id, out Running? instance) || !instance.TryEnter())
        {
            return false;
        }

        try
        {
            await instance.Server.Process(requests.For(context, identity));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            instance.Log.Write("error", "Portal", $"{context.Request.Method} {context.Request.Path} failed.\n{exception}");
            logger.LogWarning("Module {Id} failed to answer {Path}: {Reason}", id, context.Request.Path.Value, exception.Message);
            if (context.Response.HasStarted)
            {
                context.Abort();
            }
            else
            {
                context.Response.Clear();
                context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            }
        }
        finally
        {
            instance.Leave();
        }

        return true;
    }

    /// <inheritdoc />
    public void Stopping()
    {
        foreach (Running instance in running.Values)
        {
            instance.Signal();
        }
    }

    /// <inheritdoc />
    public async Task StopAll(CancellationToken cancellation = default)
    {
        await Task.WhenAll(running.Keys.ToArray().Select(Halt));
        await workers.Shutdown(cancellation);
    }

    /// <inheritdoc />
    public void Dispose()
        => AppDomain.CurrentDomain.UnhandledException -= Record;

    private async Task CatchUp(string id, Running instance, CancellationToken cancellation)
    {
        // What would be removed now would not be written down, so it waits for the end of maintenance.
        if (maintenance.IsClosed)
        {
            return;
        }

        foreach (DeletionRecord record in await deletions.Pending(id, cancellation))
        {
            // One that fails is heard of again, when the module starts and every hour.
            if (await Ask(id, instance, "Deleting an account", hooks => hooks.DeleteAccount(record.UserId, record.WithContent, cancellation)))
            {
                await deletions.Done(record.UserId, id, cancellation);
            }
        }
    }

    // Runs something on the hooks of a module, and tells whether all of it went through.
    private async Task<bool> Ask(string id, Running instance, string what, Func<IPortalModuleHooks, Task> ask)
    {
        if (!instance.TryEnter())
        {
            return false;
        }

        try
        {
            foreach (IPortalModuleHooks hooks in instance.Services.GetServices<IPortalModuleHooks>())
            {
                await ask(hooks);
            }

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            instance.Log.Write("error", "Portal", $"{what} failed.\n{exception}");
            logger.LogWarning("Module {Id}: {What} failed: {Reason}", id, what, exception.Message);
            return false;
        }
        finally
        {
            instance.Leave();
        }
    }

    private string Name(string id)
        => catalog.Find(id)?.Manifest.Name ?? id;

    private async Task<Running> Launch(AppRecord app, ModuleLog log, CancellationToken cancellation)
    {
        BuiltInModule built = catalog.Find(app.Id) ?? throw new PortalException("The portal does not come with this module.");
        LoadedModule module = await files.Extract(built, folders.Built(app.Id), cancellation);
        IReadOnlyDictionary<string, string> saved = await apps.Settings(app.Id, cancellation);
        WorkerSpec? worker = app.Manifest.Worker is { } program
            ? new WorkerSpec { Id = app.Id, Program = Path.Combine(module.Worker, program), Data = folders.Worker(app.Id), Socket = folders.Socket(app.Id) }
            : null;
        if (worker is not null)
        {
            if (!File.Exists(worker.Program))
            {
                throw new PortalException($"It does not have its worker, {app.Manifest.Worker}.");
            }

            Private(worker.Data);
            Private(Path.GetDirectoryName(worker.Socket)!);
        }

        ModuleServer server = new();
        WebApplication web = loader.Build(module, new ModuleOptions
        {
            Name = app.Manifest.Name,
            DataFolder = folders.Data(app.Id),
            Settings = app.Manifest.Settings.ToDictionary(setting => setting.Id, setting => saved.GetValueOrDefault(setting.Id, setting.Default)),
            Portal = portals.Create(app.Id, folders.Data(app.Id), worker?.Socket),
            Server = server,
            Log = log,
        });
        try
        {
            await web.StartAsync(cancellation);
            if (worker is null)
            {
                await workers.Remove(app.Id, cancellation);
            }
            else if (!maintenance.IsClosed)
            {
                await workers.Start(worker, cancellation);
            }
        }
        catch
        {
            await web.DisposeAsync();
            throw;
        }

        return new Running(web, server, log, logger);
    }

    private async Task Halt(string id)
    {
        failed.TryRemove(id, out _);
        if (running.TryRemove(id, out Running? instance))
        {
            await instance.DisposeAsync();
        }
    }

    private void Private(string folder)
    {
        UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(folder, mode);
        File.SetUnixFileMode(folder, mode);
    }

    private string Describe(Exception exception)
    {
        Exception cause = exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;
        string first = cause.Message.Split('\n')[0];
        return first.Length > 300 ? $"{first[..300]}..." : first;
    }

    // An exception nothing caught ends the process. Which module's code it came through is noted for the next start.
    private void Record(object sender, UnhandledExceptionEventArgs arguments)
    {
        for (Exception? exception = arguments.ExceptionObject as Exception; exception is not null; exception = exception.InnerException)
        {
            foreach (StackFrame frame in new StackTrace(exception).GetFrames())
            {
                if (frame.GetMethod()?.Module.Assembly.GetName().Name is { } assembly && Of(assembly) is { } module)
                {
                    crashes.Crashed(module.Id);
                    return;
                }
            }
        }
    }

    // The module an assembly belongs to: its own, or one named after it, as its other projects are.
    private BuiltInModule? Of(string assembly)
        => catalog.Modules.FirstOrDefault(module => module.Assembly.GetName().Name is { } name && (assembly == name || assembly.StartsWith($"{name}.", StringComparison.Ordinal)));

    // One started web app of a module, with a count of the requests in it so that it is not taken away under them.
    private sealed class Running(WebApplication web, IModuleServer server, ModuleLog log, ILogger logger) : IAsyncDisposable
    {
        private readonly Lock counting = new();
        private readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int inside;
        private bool closed;

        public IServiceProvider Services => web.Services;

        public IModuleServer Server => server;

        public ModuleLog Log => log;

        public bool TryEnter()
        {
            lock (counting)
            {
                if (closed)
                {
                    return false;
                }

                inside++;
                return true;
            }
        }

        public void Leave()
        {
            lock (counting)
            {
                if (--inside == 0 && closed)
                {
                    drained.TrySetResult();
                }
            }
        }

        // Lets long requests, such as WebSockets that watch for it, end.
        public void Signal()
            => web.Lifetime.StopApplication();

        public async ValueTask DisposeAsync()
        {
            lock (counting)
            {
                closed = true;
                if (inside == 0)
                {
                    drained.TrySetResult();
                }
            }

            try
            {
                Signal();
                await Task.WhenAny(drained.Task, Task.Delay(TimeSpan.FromSeconds(3)));
                using CancellationTokenSource limit = new(TimeSpan.FromSeconds(3));
                await web.StopAsync(limit.Token);
                await web.DisposeAsync();
            }
            catch (Exception exception)
            {
                log.Write("error", "Portal", $"Stopping failed.\n{exception}");
                logger.LogWarning("A module did not stop cleanly: {Reason}", exception.Message);
            }
        }
    }
}
