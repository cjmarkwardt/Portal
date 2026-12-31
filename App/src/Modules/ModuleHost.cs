namespace Markwardt.Portal;

/// <summary>
/// Runs the work of the enabled modules inside the portal, and asks them what the portal needs to know.
/// </summary>
internal interface IModuleHost : IAccountHooks
{
    /// <summary>Starts a module's background work and its worker, or starts them anew.</summary>
    /// <param name="app">The module and its settings' owner.</param>
    /// <param name="cancellation">Cancels the start.</param>
    /// <returns>Once started.</returns>
    /// <exception cref="PortalException">The module did not start.</exception>
    Task Start(AppRecord app, CancellationToken cancellation = default);

    /// <summary>Ends a module's requests, background work and worker.</summary>
    /// <param name="id">The module.</param>
    /// <param name="cancellation">Cancels the stop.</param>
    /// <returns>Once stopped.</returns>
    Task Stop(string id, CancellationToken cancellation = default);

    /// <summary>Reads the settings of a module again.</summary>
    /// <param name="id">The module.</param>
    /// <param name="cancellation">Cancels the reading.</param>
    /// <returns>Once read.</returns>
    Task LoadSettings(string id, CancellationToken cancellation = default);

    /// <summary>Tells a running module that the version running is staying.</summary>
    /// <param name="id">The module.</param>
    /// <param name="cancellation">Cancels it.</param>
    /// <returns>Once told.</returns>
    Task Settle(string id, CancellationToken cancellation = default);

    /// <summary>Tells every running module that maintenance is about to start, so that it pauses its work, and stops the workers.</summary>
    /// <param name="cancellation">Cancels it.</param>
    /// <returns>Once paused.</returns>
    Task EnterMaintenance(CancellationToken cancellation = default);

    /// <summary>Asks something of the hooks of a running module.</summary>
    /// <param name="id">The module.</param>
    /// <param name="what">What is asked, for the log.</param>
    /// <param name="ask">Asks it of one of the module's hooks.</param>
    /// <returns>Whether it is running and all of it went through.</returns>
    Task<bool> Ask(string id, string what, Func<IPortalModuleHooks, Task> ask);

    /// <summary>Tells whether a module is running.</summary>
    /// <param name="id">The module.</param>
    /// <returns>Whether it is.</returns>
    bool IsRunning(string id);

    /// <summary>Tells every module that the portal is about to stop.</summary>
    void Stopping();

    /// <summary>Stops every module; a worker that can outlive the portal goes on.</summary>
    /// <param name="cancellation">Cancels it.</param>
    /// <returns>Once stopped.</returns>
    Task StopAll(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModuleHost(
    IServiceProvider services,
    IModuleCatalog catalog,
    IModuleStates states,
    IModuleLogs logs,
    IModuleFiles files,
    IAppStore apps,
    IAppFolders folders,
    IWorkerHost workers,
    IDeletionList deletions,
    IMaintenance maintenance,
    PortalInstallation installation,
    PortalConfig config,
    ILogger<ModuleHost> logger) : IModuleHost
{
    private readonly TimeSpan pausing = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<string, IReadOnlyList<IHostedService>> work = new();

    /// <inheritdoc />
    public async Task Start(AppRecord app, CancellationToken cancellation = default)
    {
        await Halt(app.Id);
        using IDisposable log = logs.Enter(app.Id);
        try
        {
            // Before anything that may fail: a worker must not go on writing because its module did not start.
            if (maintenance.IsClosed)
            {
                await workers.Stop(app.Id, cancellation);
            }

            // With a limit, so that a module that hangs does not hang the portal.
            await Task.Run(() => Launch(app, cancellation), cancellation).WaitAsync(TimeSpan.FromSeconds(config.StartTimeoutSeconds), cancellation);
            logs.Of(app.Id).Write("information", "Portal", $"Started with portal {installation.Version}.");
            await CatchUp(app.Id, cancellation);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logs.Of(app.Id).Write("error", "Portal", $"Did not start with portal {installation.Version}.\n{exception}");
            logger.LogError(exception, "Module {Id} did not start.", app.Id);
            await Halt(app.Id);
            throw new PortalException(exception is TimeoutException ? $"It did not start within {config.StartTimeoutSeconds} seconds." : Describe(exception), exception);
        }
    }

    /// <inheritdoc />
    public async Task Stop(string id, CancellationToken cancellation = default)
    {
        await Halt(id);
        await workers.Stop(id, cancellation);
    }

    /// <inheritdoc />
    public async Task LoadSettings(string id, CancellationToken cancellation = default)
        => states.Of(id).Settings = await apps.Settings(id, cancellation);

    /// <inheritdoc />
    public async Task Settle(string id, CancellationToken cancellation = default)
        => await Ask(id, "Settling", hooks => hooks.Settled(cancellation));

    /// <inheritdoc />
    public async Task SetDisabled(string userId, bool disabled, CancellationToken cancellation = default)
    {
        // Modules in maintenance write nothing; they are told when it ends.
        if (maintenance.IsClosed)
        {
            return;
        }

        foreach (BuiltInModule module in catalog.Modules)
        {
            await Ask(module.Id, disabled ? "Disabling an account" : "Enabling an account", hooks => hooks.SetDisabled(userId, disabled, cancellation));
        }
    }

    /// <inheritdoc />
    public async Task EnterMaintenance(CancellationToken cancellation = default)
    {
        foreach (BuiltInModule module in catalog.Modules)
        {
            try
            {
                await Ask(module.Id, "Entering maintenance", hooks => hooks.EnterMaintenance(cancellation)).WaitAsync(pausing, cancellation);
            }
            catch (TimeoutException)
            {
                logger.LogWarning("Module {Id} did not pause in time and is stopped as it is.", module.Id);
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
    {
        using IDisposable? inside = states.Of(id).Enter(() => { });
        if (inside is null)
        {
            return false;
        }

        using IDisposable log = logs.Enter(id);
        try
        {
            foreach (IPortalModuleHooks hooks in services.GetKeyedServices<IPortalModuleHooks>(id))
            {
                await ask(hooks);
            }

            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Module {Id}: {What} failed.", id, what);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> DeletionWarnings(string userId, CancellationToken cancellation = default)
    {
        List<string> warnings = [];
        foreach (BuiltInModule module in catalog.Modules.Where(module => IsRunning(module.Id)))
        {
            if (!await Ask(module.Id, "Warning of a deletion", async hooks => warnings.AddRange(await hooks.DeletionWarnings(userId, cancellation))))
            {
                warnings.Add($"{module.Manifest.Name} could not say what would be left behind.");
            }
        }

        return warnings;
    }

    /// <inheritdoc />
    public async Task ForgetDevices(string userId, CancellationToken cancellation = default)
    {
        foreach (BuiltInModule module in catalog.Modules)
        {
            await Ask(module.Id, "Forgetting devices", hooks => hooks.ForgetDevices(userId, cancellation));
        }
    }

    /// <inheritdoc />
    public async Task CatchUp(CancellationToken cancellation = default)
    {
        foreach (BuiltInModule module in catalog.Modules)
        {
            await CatchUp(module.Id, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Export(string userId, Func<string, Func<IPortalExport, Task>, Task> export, CancellationToken cancellation = default)
    {
        foreach (BuiltInModule module in catalog.Modules.Where(module => IsRunning(module.Id)))
        {
            // What is missing is said in the zip, rather than handing out one that only looks whole.
            if (!await Ask(module.Id, "Exporting an account", hooks => export(module.Id, to => hooks.Export(userId, to, cancellation))))
            {
                await export(module.Id, async to =>
                {
                    await using Stream note = await to.Create("export-failed.txt", cancellation);
                    await note.WriteAsync(Encoding.UTF8.GetBytes($"{module.Manifest.Name} could not add what it holds. Try again later, or ask an administrator.\n"), cancellation);
                });
            }
        }
    }

    /// <inheritdoc />
    public bool IsRunning(string id)
        => states.Of(id).IsRunning;

    /// <inheritdoc />
    public void Stopping()
    {
        foreach (BuiltInModule module in catalog.Modules)
        {
            states.Of(module.Id).Signal();
        }
    }

    /// <inheritdoc />
    public async Task StopAll(CancellationToken cancellation = default)
    {
        await Task.WhenAll(catalog.Modules.Select(module => Halt(module.Id)));
        await workers.Shutdown(cancellation);
    }

    private async Task CatchUp(string id, CancellationToken cancellation)
    {
        // What would be removed now would not be written down, so it waits for the end of maintenance.
        if (maintenance.IsClosed || !IsRunning(id))
        {
            return;
        }

        foreach (DeletionRecord record in await deletions.Pending(id, cancellation))
        {
            // One that fails is heard of again, when the module starts and every hour.
            if (await Ask(id, "Deleting an account", hooks => hooks.DeleteAccount(record.UserId, record.WithContent, cancellation)))
            {
                await deletions.Done(record.UserId, id, cancellation);
            }
        }
    }

    private async Task Launch(AppRecord app, CancellationToken cancellation)
    {
        Directory.CreateDirectory(folders.Data(app.Id));
        await LoadSettings(app.Id, cancellation);
        WorkerSpec? worker = null;
        if (app.Manifest.Worker is { } program)
        {
            BuiltInModule built = catalog.Find(app.Id) ?? throw new PortalException("The portal does not come with this module.");
            worker = new WorkerSpec { Id = app.Id, Program = Path.Combine(await files.Extract(built, folders.Built(app.Id), cancellation), program), Data = folders.Worker(app.Id), Socket = folders.Socket(app.Id) };
            if (!File.Exists(worker.Program))
            {
                throw new PortalException($"It does not have its worker, {program}.");
            }

            Private(worker.Data);
            Private(Path.GetDirectoryName(worker.Socket)!);
        }

        states.Of(app.Id).Open();
        List<IHostedService> started = [];
        work[app.Id] = started;
        foreach (IHostedService service in services.GetKeyedServices<IHostedService>(app.Id))
        {
            await service.StartAsync(cancellation);
            started.Add(service);
            Watch(app.Id, service);
        }

        if (worker is null)
        {
            await workers.Remove(app.Id, cancellation);
        }
        else if (!maintenance.IsClosed)
        {
            await workers.Start(worker, cancellation);
        }
    }

    // The portal's host does not see these, so what ends one is said here.
    private void Watch(string id, IHostedService service)
    {
        if (service is BackgroundService { ExecuteTask: { } running })
        {
            running.ContinueWith(
                task =>
                {
                    using IDisposable log = logs.Enter(id);
                    logger.LogError(task.Exception, "Background work of module {Id} failed.", id);
                },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }
    }

    private async Task Halt(string id)
    {
        using IDisposable log = logs.Enter(id);
        await states.Of(id).Close();
        if (!work.TryRemove(id, out IReadOnlyList<IHostedService>? running))
        {
            return;
        }

        foreach (IHostedService service in running.Reverse())
        {
            try
            {
                using CancellationTokenSource limit = new(TimeSpan.FromSeconds(3));
                await service.StopAsync(limit.Token);
                if (service is IAsyncDisposable disposable)
                {
                    await disposable.DisposeAsync();
                }
                else
                {
                    (service as IDisposable)?.Dispose();
                }
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Module {Id} did not stop cleanly.", id);
            }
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
}
