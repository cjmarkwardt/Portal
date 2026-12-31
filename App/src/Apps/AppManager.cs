namespace Markwardt.Portal;

/// <summary>
/// The life of the portal's modules: starting and stopping them, and what an administrator decides about them.
/// </summary>
internal interface IAppManager
{
    /// <summary>Gets what completes once the portal has started the modules it was to start.</summary>
    Task Ready { get; }

    /// <summary>Gets why the portal could not start, or <see langword="null" />.</summary>
    string? Failure { get; }

    /// <summary>Enables a module and starts it, or starts it anew.</summary>
    Task Start(string id, CancellationToken cancellation = default);

    /// <summary>Disables a module, which closes it and ends its work. Its data is kept.</summary>
    Task Stop(string id, CancellationToken cancellation = default);

    /// <summary>Saves settings, where <see langword="null" /> returns one to its default. The module sees them at once.</summary>
    /// <param name="id">The module.</param>
    /// <param name="values">The settings to change.</param>
    /// <param name="cancellation">Cancels the saving.</param>
    /// <returns>Once saved.</returns>
    Task SaveSettings(string id, IReadOnlyDictionary<string, string?> values, CancellationToken cancellation = default);

    /// <summary>Moves a module to another subdomain, once that is seen to reach this portal.</summary>
    Task SetSubdomain(string id, string subdomain, CancellationToken cancellation = default);

    /// <summary>
    /// Starts the enabled modules, which is done once, when the portal starts. A module is part of the portal, so one
    /// that does not start is a failure of the portal's start; after an update that has the version before put back.
    /// </summary>
    /// <exception cref="PortalException">A module did not start.</exception>
    Task StartAll(CancellationToken cancellation = default);

    /// <summary>Starts every enabled module anew, as when maintenance begins or ends.</summary>
    Task Reload(CancellationToken cancellation = default);

    /// <summary>Tells whether a module is running.</summary>
    /// <param name="id">The module.</param>
    /// <returns>Whether it is.</returns>
    bool IsRunning(string id);

    /// <summary>Reads the end of a module's log.</summary>
    Task<string> Log(string id, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AppManager(
    IAppStore apps,
    IModuleHost host,
    IPortalUpdater updater,
    IAppFolders folders,
    ISettingsStore settings,
    IReachability reachability,
    PortalConfig config) : IAppManager
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();

    private readonly SemaphoreSlim naming = new(1, 1);

    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    public Task Ready => ready.Task;

    /// <inheritdoc />
    public string? Failure { get; private set; }

    /// <inheritdoc />
    public async Task Start(string id, CancellationToken cancellation = default)
    {
        await Locked(id, async app =>
        {
            // Saved only once started: one left enabled that does not start would keep the portal from starting.
            await host.Start(app with { IsEnabled = true }, cancellation);
            await apps.Save(app with { IsEnabled = true }, cancellation);
        }, cancellation);
        await Settle(id, cancellation);
    }

    /// <inheritdoc />
    public Task Stop(string id, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            await apps.Save(app with { IsEnabled = false }, cancellation);
            await host.Stop(id, cancellation);
        }, cancellation);

    /// <inheritdoc />
    public Task SaveSettings(string id, IReadOnlyDictionary<string, string?> values, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            foreach ((string name, string? value) in values)
            {
                if (app.Manifest.Settings.Any(setting => setting.Id == name))
                {
                    await apps.SetSetting(id, name, value, cancellation);
                }
            }

            await host.LoadSettings(id, cancellation);
        }, cancellation);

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
            await apps.Register(config.PortalSubdomain, cancellation);
            foreach (AppRecord app in (await apps.List(cancellation)).Where(app => app.IsEnabled))
            {
                if (updating)
                {
                    // Said by the version before if this one does not survive the start.
                    await updater.Note($"while starting {app.Manifest.Name}", cancellation);
                }

                try
                {
                    await Locked(app.Id, current => host.Start(current, cancellation), cancellation);
                }
                catch (PortalException exception)
                {
                    Failure = $"{app.Manifest.Name} did not start: {exception.Message}";

                    // Said by the version before, once this update is undone.
                    await updater.Note(Failure, cancellation);
                    throw new PortalException(Failure, exception);
                }
            }

            updater.Confirm();

            // Requests do not wait for what modules do once settled.
            ready.TrySetResult();

            // The token of earlier portals, which the version before still used until now.
            await settings.Set("github.token", null, cancellation);
            foreach (AppRecord app in await apps.List(cancellation))
            {
                await Settle(app.Id, cancellation);
            }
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
                    await host.Start(app, cancellation);
                }
            }, cancellation);
            await Settle(listed.Id, cancellation);
        }
    }

    /// <inheritdoc />
    public bool IsRunning(string id)
        => host.IsRunning(id);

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

    private async Task Settle(string id, CancellationToken cancellation)
    {
        if (!updater.IsUnconfirmed)
        {
            await host.Settle(id, cancellation);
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
