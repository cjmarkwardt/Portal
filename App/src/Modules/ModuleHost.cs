namespace Markwardt.Portal;

/// <summary>
/// Runs the modules inside the portal.
/// </summary>
internal interface IModuleHost : IDisposable
{
    /// <summary>Starts a module and its worker, or starts it anew with its settings as they are now. Its code is loaded once for each version.</summary>
    /// <exception cref="PortalException">The module did not start.</exception>
    Task Start(AppRecord app, CancellationToken cancellation = default);

    /// <summary>Stops a module and its worker.</summary>
    Task Stop(string id, CancellationToken cancellation = default);

    /// <summary>Stops a module and no longer counts its loaded code as that of the app.</summary>
    Task Forget(string id, CancellationToken cancellation = default);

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
    private readonly IModuleLoader loader;
    private readonly IModulePortals portals;
    private readonly IModuleRequests requests;
    private readonly IAppStore apps;
    private readonly IAppFolders folders;
    private readonly ICrashLog crashes;
    private readonly IWorkerHost workers;
    private readonly PortalConfig config;
    private readonly TimeProvider time;
    private readonly ILogger<ModuleHost> logger;
    private readonly ConcurrentDictionary<(string Id, string Version), LoadedModule> loaded = new();
    private readonly ConcurrentDictionary<string, Running> running = new();
    private readonly ConcurrentDictionary<string, bool> failed = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ModuleHost" /> class.
    /// </summary>
    public ModuleHost(IModuleLoader loader, IModulePortals portals, IModuleRequests requests, IAppStore apps, IAppFolders folders, ICrashLog crashes, IWorkerHost workers, PortalConfig config, TimeProvider time, ILogger<ModuleHost> logger)
    {
        this.loader = loader;
        this.portals = portals;
        this.requests = requests;
        this.apps = apps;
        this.folders = folders;
        this.crashes = crashes;
        this.workers = workers;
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
            await crashes.Starting(app.Id, app.Version, cancellation);

            // On another thread and with a limit, so that a module that hangs does not hang the portal.
            Running started = await Task.Run(() => Launch(app, log, cancellation), cancellation)
                .WaitAsync(TimeSpan.FromSeconds(config.StartTimeoutSeconds), cancellation);
            running[app.Id] = started;
            failed.TryRemove(app.Id, out _);
            log.Write("information", "Portal", $"Started version {app.Version}.");
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            failed[app.Id] = true;
            log.Write("error", "Portal", $"Version {app.Version} did not start.\n{exception}");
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
    public async Task Forget(string id, CancellationToken cancellation = default)
    {
        await Halt(id);
        await workers.Remove(id, cancellation);
        foreach ((string Id, string Version) key in loaded.Keys.Where(key => key.Id == id))
        {
            loaded.TryRemove(key, out _);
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
            using AssemblyLoadContext.ContextualReflectionScope scope = instance.Module.Context.EnterContextualReflection();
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

    private async Task<Running> Launch(AppRecord app, ModuleLog log, CancellationToken cancellation)
    {
        string file = folders.Module(app.Id, app.Version);
        if (!File.Exists(file))
        {
            throw new PortalException("Its module file is missing: delete the module and add it again.");
        }

        if (!loaded.TryGetValue((app.Id, app.Version), out LoadedModule? module))
        {
            module = await loader.Load(app.Id, file, cancellation);
            loaded[(app.Id, app.Version)] = module;
        }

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
            using AssemblyLoadContext.ContextualReflectionScope scope = module.Context.EnterContextualReflection();
            await web.StartAsync(cancellation);
            if (worker is not null)
            {
                await workers.Start(worker, cancellation);
            }
            else
            {
                await workers.Remove(app.Id, cancellation);
            }
        }
        catch
        {
            await web.DisposeAsync();
            throw;
        }

        return new Running(module, web, server, log, logger);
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
                if (frame.GetMethod()?.Module.Assembly is { } assembly && AssemblyLoadContext.GetLoadContext(assembly) is ModuleContext context)
                {
                    crashes.Crashed(context.Id);
                    return;
                }
            }
        }
    }

    // One started web app of a module, with a count of the requests in it so that it is not taken away under them.
    private sealed class Running(LoadedModule module, WebApplication web, IModuleServer server, ModuleLog log, ILogger logger) : IAsyncDisposable
    {
        private readonly Lock counting = new();
        private readonly TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int inside;
        private bool closed;

        public LoadedModule Module => module;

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
