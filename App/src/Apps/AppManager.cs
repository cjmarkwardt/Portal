namespace Markwardt.Portal;

/// <summary>
/// The life of the portal's modules: starting and stopping them, and what an administrator decides about them.
/// </summary>
internal interface IAppManager
{
    /// <summary>Gets what completes once the portal has started the modules it was to start.</summary>
    Task Ready { get; }

    /// <summary>Gets a value indicating whether the portal is ending so that the update it came with is undone.</summary>
    bool IsUndoing { get; }

    /// <summary>Enables a module and starts it, or starts it anew.</summary>
    Task Start(string id, CancellationToken cancellation = default);

    /// <summary>Disables a module, which closes it and ends its work. Its data is kept.</summary>
    Task Stop(string id, CancellationToken cancellation = default);

    /// <summary>Saves settings, where <see langword="null" /> returns one to its default, and restarts a running module.</summary>
    Task SaveSettings(string id, IReadOnlyDictionary<string, string?> values, CancellationToken cancellation = default);

    /// <summary>Moves a module to another subdomain, once that is seen to reach this portal.</summary>
    Task SetSubdomain(string id, string subdomain, CancellationToken cancellation = default);

    /// <summary>
    /// Starts the enabled modules, which is done once, when the portal starts. After an update this also decides it:
    /// a module that ran before and does not start has the portal restarted on the version before.
    /// </summary>
    Task StartAll(CancellationToken cancellation = default);

    /// <summary>Starts every enabled module anew, as when maintenance begins or ends.</summary>
    Task Reload(CancellationToken cancellation = default);

    /// <summary>Test-loads the modules with the portal that waits for a restart, and describes what does not load.</summary>
    Task<IReadOnlyList<string>> Verify(CancellationToken cancellation = default);

    /// <summary>Tells what a module is doing.</summary>
    AppState State(string id);

    /// <summary>Reads the end of a module's log.</summary>
    Task<string> Log(string id, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AppManager(
    IAppStore apps,
    IModuleHost host,
    IModuleCheck check,
    ICrashLog crashes,
    IPortalUpdater updater,
    IAppFolders folders,
    ISettingsStore settings,
    IReachability reachability,
    IRestart restart,
    PortalConfig config,
    ILogger<AppManager> logger) : IAppManager
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();

    private readonly SemaphoreSlim naming = new(1, 1);

    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    public Task Ready => ready.Task;

    /// <inheritdoc />
    public bool IsUndoing { get; private set; }

    /// <inheritdoc />
    public async Task Start(string id, CancellationToken cancellation = default)
    {
        await Locked(id, async app =>
        {
            crashes.Clear(id);
            AppRecord started = await Run(app with { IsEnabled = true }, cancellation);
            await apps.Save(started, cancellation);
            if (started.Error is not null)
            {
                throw new PortalException(started.Error);
            }
        }, cancellation);
        await Settle(id, cancellation);
    }

    /// <inheritdoc />
    public Task Stop(string id, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            await apps.Save(app with { IsEnabled = false, Error = null }, cancellation);
            await host.Stop(id, cancellation);
        }, cancellation);

    /// <inheritdoc />
    public async Task SaveSettings(string id, IReadOnlyDictionary<string, string?> values, CancellationToken cancellation = default)
    {
        await Locked(id, async app =>
        {
            foreach ((string name, string? value) in values)
            {
                if (app.Manifest.Settings.Any(setting => setting.Id == name))
                {
                    await apps.SetSetting(id, name, value, cancellation);
                }
            }

            if (app.IsEnabled)
            {
                AppRecord started = await Run(app, cancellation);
                await apps.Save(started, cancellation);
                if (started.Error is not null)
                {
                    throw new PortalException($"The settings were saved, but the module did not start. {started.Error}");
                }
            }
        }, cancellation);
        await Settle(id, cancellation);
    }

    /// <inheritdoc />
    public async Task SetSubdomain(string id, string subdomain, CancellationToken cancellation = default)
    {
        await naming.WaitAsync(cancellation);
        try
        {
            await Locked(id, async app =>
            {
                string name = subdomain.Trim().ToLowerInvariant();
                if (!Subdomain.IsValid(name))
                {
                    throw new PortalException("A subdomain has up to 63 letters, digits and hyphens, and does not start or end with a hyphen.");
                }

                if (name == app.Subdomain)
                {
                    return;
                }

                if (name == config.PortalSubdomain || await apps.IsTaken(name, id, cancellation))
                {
                    throw new PortalException($"{config.Host(name)} is already in use.");
                }

                // Another program may have the name, with a record and rule of its own.
                if (!await reachability.Reaches(config.Url(name), cancellation))
                {
                    throw new PortalException($"{config.Url(name)} does not reach this portal, so nothing was changed. Check the tunnel and DNS.");
                }

                await apps.Move(id, name, cancellation);
            }, cancellation);
        }
        finally
        {
            naming.Release();
        }
    }

    /// <inheritdoc />
    public async Task StartAll(CancellationToken cancellation = default)
    {
        try
        {
            bool updating = updater.IsUnconfirmed;
            foreach (string added in await apps.Register(updater.Version, config.PortalSubdomain, cancellation))
            {
                // Never ran, so that not starting does not undo the update that brought it.
                await settings.Set(Ran(added), "0", cancellation);
            }

            foreach (AppRecord app in await apps.List(cancellation))
            {
                if (!app.IsEnabled)
                {
                    continue;
                }

                try
                {
                    string? failure = null;
                    await Locked(app.Id, async current => failure = await Boot(current, updating, cancellation), cancellation);
                    if (failure is not null)
                    {
                        await Undo($"{app.Manifest.Name} did not start: {failure}", cancellation);
                        return;
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogError(exception, "Module {Id} could not be started.", app.Id);
                    if (updating && updater.CanUndo)
                    {
                        await Undo($"{app.Manifest.Name} could not be started: {exception.Message}", cancellation);
                        return;
                    }
                }
            }

            updater.Confirm();

            // Requests do not wait for what modules do once settled.
            ready.TrySetResult();
            await Finish(cancellation);
        }
        finally
        {
            ready.TrySetResult();
        }
    }

    /// <inheritdoc />
    public async Task Reload(CancellationToken cancellation = default)
    {
        foreach (AppRecord listed in (await apps.List(cancellation)).Where(app => app.IsEnabled))
        {
            await Locked(listed.Id, async app =>
            {
                if (app.IsEnabled)
                {
                    await apps.Save(await Run(app, cancellation), cancellation);
                }
            }, cancellation);
            await Settle(listed.Id, cancellation);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Verify(CancellationToken cancellation = default)
    {
        if (updater.QueuedExecutable is not { } executable)
        {
            return [];
        }

        List<ModuleToCheck> modules = [];
        Dictionary<string, string> names = [];
        foreach (AppRecord app in (await apps.List(cancellation)).Where(app => app.IsEnabled))
        {
            IReadOnlyDictionary<string, string> saved = await apps.Settings(app.Id, cancellation);
            names[app.Id] = app.Manifest.Name;
            modules.Add(new ModuleToCheck
            {
                Id = app.Id,
                Settings = app.Manifest.Settings.ToDictionary(setting => setting.Id, setting => saved.GetValueOrDefault(setting.Id, setting.Default)),
            });
        }

        return [.. (await check.Run(modules, executable, cancellation)).Select(problem => $"{names.GetValueOrDefault(problem.Id, problem.Id)}: {problem.Error}")];
    }

    /// <inheritdoc />
    public AppState State(string id)
        => host.State(id);

    /// <inheritdoc />
    public async Task<string> Log(string id, CancellationToken cancellation = default)
    {
        string path = folders.Log(id);
        if (!File.Exists(path))
        {
            return string.Empty;
        }

        await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(Math.Max(0, stream.Length - 64 * 1024), SeekOrigin.Begin);
        using StreamReader reader = new(stream);
        return await reader.ReadToEndAsync(cancellation);
    }

    private string Ran(string id)
        => $"module.ran.{id}";

    // Starts an enabled module when the portal starts, and returns why the update has to be undone, if it has to.
    private async Task<string?> Boot(AppRecord app, bool updating, CancellationToken cancellation)
    {
        if (await crashes.Interrupted(app.Id, cancellation) is { } starting)
        {
            crashes.Started(app.Id);

            // Of another version of the portal, it is one whose update has been undone, which says so itself.
            if (starting == updater.Version)
            {
                await TurnOff(app, "It took the portal down while starting, so it was disabled.", cancellation);
                return null;
            }
        }

        if (await crashes.Repeated(app.Id, cancellation))
        {
            crashes.Clear(app.Id);
            await TurnOff(app, "It took the portal down again and again, so it was disabled.", cancellation);
            return null;
        }

        // Nothing is saved of a module from before the portal kept this: then it ran unless it said otherwise.
        bool ran = await settings.Get(Ran(app.Id), cancellation) is { } saved ? saved == "1" : app.Error is null;
        if (updating)
        {
            // Said by the version before if this one does not survive the start.
            await updater.Note($"while starting {app.Manifest.Name}", cancellation);
        }

        AppRecord started = await Run(app, cancellation);
        if (started.Error is not null && updating && ran && updater.CanUndo)
        {
            return started.Error;
        }

        await apps.Save(started, cancellation);
        return null;
    }

    private async Task Undo(string reason, CancellationToken cancellation)
    {
        logger.LogError("The update is undone: {Reason}", reason);
        IsUndoing = true;
        await updater.Note(reason, cancellation);
        restart.Request();
    }

    // What waits until the version running is staying.
    private async Task Finish(CancellationToken cancellation)
    {
        // The token of earlier portals, which the version before still used until now.
        await settings.Set("github.token", null, cancellation);
        foreach (AppRecord app in await apps.List(cancellation))
        {
            if (host.State(app.Id) == AppState.Running)
            {
                await Settle(app.Id, cancellation);
            }
        }
    }

    private async Task Settle(string id, CancellationToken cancellation)
    {
        if (!updater.IsUnconfirmed)
        {
            await host.Settle(id, cancellation);
        }
    }

    private async Task TurnOff(AppRecord app, string reason, CancellationToken cancellation)
    {
        logger.LogWarning("Module {Id}: {Reason}", app.Id, reason);
        await apps.Save(app with { IsEnabled = false, Error = reason }, cancellation);
        await host.Stop(app.Id, cancellation);
    }

    // Starts the module; the outcome is in the returned record.
    private async Task<AppRecord> Run(AppRecord app, CancellationToken cancellation)
    {
        try
        {
            await host.Start(app, cancellation);
            await settings.Set(Ran(app.Id), "1", cancellation);
            return app with { Error = null };
        }
        catch (PortalException exception)
        {
            // Kept while an update can be undone, so that it is judged by what was so before it.
            if (!updater.IsUnconfirmed)
            {
                await settings.Set(Ran(app.Id), "0", cancellation);
            }

            return app with { Error = exception.Message };
        }
    }

    private async Task Locked(string id, Func<AppRecord, Task> action, CancellationToken cancellation)
    {
        SemaphoreSlim gate = locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellation);
        try
        {
            await action(await apps.Find(id, cancellation) ?? throw new PortalException("There is no such module."));
        }
        finally
        {
            gate.Release();
        }
    }
}
