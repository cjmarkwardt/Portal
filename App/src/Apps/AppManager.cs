namespace Markwardt.Portal;

/// <summary>
/// The life of the installed apps: adding, updating, running and removing them.
/// </summary>
internal interface IAppManager
{
    /// <summary>Installs the newest release of a repository, named by its GitHub address, and returns the app's identifier.</summary>
    Task<string> Add(string repository, string subdomain, CancellationToken cancellation = default);

    /// <summary>Installs the newest release, going back to the installed one when the new one does not start.</summary>
    Task Update(string id, CancellationToken cancellation = default);

    /// <summary>Removes an app, and its data when asked.</summary>
    Task Delete(string id, bool purge, CancellationToken cancellation = default);

    /// <summary>Starts an app and keeps it running.</summary>
    Task Start(string id, CancellationToken cancellation = default);

    /// <summary>Stops an app and keeps it stopped.</summary>
    Task Stop(string id, CancellationToken cancellation = default);

    /// <summary>Saves settings, where <see langword="null" /> returns one to its default, and restarts a running app.</summary>
    Task SaveSettings(string id, IReadOnlyDictionary<string, string?> values, CancellationToken cancellation = default);

    /// <summary>Moves an app to another subdomain.</summary>
    Task SetSubdomain(string id, string subdomain, CancellationToken cancellation = default);

    /// <summary>Sets who the app's mail is from.</summary>
    Task SetSender(string id, string? name, string? address, CancellationToken cancellation = default);

    /// <summary>Looks for a newer release of an app.</summary>
    Task CheckForUpdate(string id, CancellationToken cancellation = default);

    /// <summary>Looks for newer releases of every app, noting failures on the app.</summary>
    Task CheckForUpdates(CancellationToken cancellation = default);

    /// <summary>Starts the apps that should run and do not.</summary>
    Task Reconcile(CancellationToken cancellation = default);

    /// <summary>Tells what an app is doing.</summary>
    Task<AppState> State(string id, CancellationToken cancellation = default);

    /// <summary>Reads the end of an app's output.</summary>
    Task<string> Log(string id, CancellationToken cancellation = default);

    /// <summary>Keeps the output files of the apps from growing without end.</summary>
    Task TrimLogs(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class AppManager(
    IAppStore apps,
    IReleaseSource releases,
    IAppPackage package,
    IAppRunner runner,
    IAppClients clients,
    IHealthProbe probe,
    IAppFolders folders,
    PortalConfig config,
    ILogger<AppManager> logger) : IAppManager
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> locks = new();

    private readonly SemaphoreSlim naming = new(1, 1);

    private readonly int logSize = 5 * 1024 * 1024;

    /// <inheritdoc />
    public async Task<string> Add(string repository, string subdomain, CancellationToken cancellation = default)
    {
        repository = ReleaseSource.RepositoryOf(repository) ?? throw new PortalException("Enter a GitHub repository URL.");
        await naming.WaitAsync(cancellation);
        try
        {
            subdomain = await Unused(subdomain, null, cancellation);
            ReleaseInfo release = await releases.Latest(repository, cancellation)
                ?? throw new PortalException($"{repository} has no release, or the portal cannot see it.");
            string staging = Path.Combine(config.DataFolder, "staging", Guid.NewGuid().ToString("N"));
            AppRecord app;
            try
            {
                PortalManifest manifest = await package.Fetch(release, staging, cancellation);
                if (await apps.Find(manifest.Id, cancellation) is not null)
                {
                    throw new PortalException($"The app '{manifest.Id}' is already installed.");
                }

                Place(staging, folders.Release(manifest.Id, release.Version));
                app = new AppRecord { Manifest = manifest, Repository = repository, Subdomain = subdomain, Version = release.Version, LatestVersion = release.Version };
                await apps.Save(app, cancellation);
            }
            finally
            {
                Discard(staging);
            }

            // It stays installed when it does not start: settings it needs can only be filled in once it is here.
            await apps.Save(await Run(app, CancellationToken.None), CancellationToken.None);
            return app.Id;
        }
        finally
        {
            naming.Release();
        }
    }

    /// <inheritdoc />
    public Task Update(string id, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            ReleaseInfo release = await releases.Latest(app.Repository, cancellation) ?? throw new PortalException($"{app.Repository} has no release.");
            if (!ReleaseVersion.IsNewer(release.Version, app.Version))
            {
                await apps.Save(app with { LatestVersion = release.Version }, cancellation);
                throw new PortalException($"{app.Manifest.Name} is up to date at {app.Version}.");
            }

            string staging = Path.Combine(config.DataFolder, "staging", Guid.NewGuid().ToString("N"));
            PortalManifest manifest;
            try
            {
                manifest = await package.Fetch(release, staging, cancellation);
                if (manifest.Id != app.Id)
                {
                    throw new PortalException($"Release {release.Version} is of the app '{manifest.Id}', not '{app.Id}'.");
                }

                Place(staging, folders.Release(id, release.Version));
            }
            finally
            {
                Discard(staging);
            }

            // From here on the switch is carried through even when the request that asked for it is gone.
            AppRecord updated = app with { Manifest = manifest, Version = release.Version, PreviousVersion = app.Version, LatestVersion = release.Version };
            await apps.Save(updated, CancellationToken.None);
            AppRecord started = await Run(updated, CancellationToken.None);
            if (started.Error is not null)
            {
                string failure = $"Version {release.Version} did not start, so {app.Version} was restored. {started.Error}";
                AppRecord restored = await Run(app with { LatestVersion = release.Version }, CancellationToken.None);
                await apps.Save(restored with { Error = restored.Error is null ? failure : $"{failure} The restored version did not start either: {restored.Error}" }, CancellationToken.None);
                Discard(folders.Release(id, release.Version));
                await StopIfDisabled(app, CancellationToken.None);
                throw new PortalException(failure);
            }

            await apps.Save(started, CancellationToken.None);
            await apps.KeepGrants(id, [.. manifest.Permissions.Select(permission => permission.Id)], CancellationToken.None);
            foreach (string folder in Directory.GetDirectories(folders.Releases(id)))
            {
                if (Path.GetFileName(folder) != started.Version && Path.GetFileName(folder) != started.PreviousVersion)
                {
                    Discard(folder);
                }
            }

            await StopIfDisabled(app, CancellationToken.None);
        }, cancellation);

    /// <inheritdoc />
    public Task Delete(string id, bool purge, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            await runner.Remove(id, cancellation);
            clients.Reset(id);
            await apps.Delete(id, cancellation);
            Discard(folders.Releases(id));
            foreach (string file in (string[])[folders.Settings(id), folders.Environment(id), folders.Log(id), $"{folders.Log(id)}.1", folders.Socket(id)])
            {
                Remove(file);
            }

            if (purge)
            {
                Discard(folders.Root(id));
            }
        }, cancellation);

    /// <inheritdoc />
    public Task Start(string id, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            AppRecord started = await Run(app with { IsEnabled = true }, cancellation);
            await apps.Save(started, cancellation);
            if (started.Error is not null)
            {
                throw new PortalException(started.Error);
            }
        }, cancellation);

    /// <inheritdoc />
    public Task Stop(string id, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            await apps.Save(app with { IsEnabled = false, Error = null }, cancellation);
            await runner.Stop(id, cancellation);
            clients.Reset(id);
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

            if (app.IsEnabled)
            {
                AppRecord started = await Run(app, cancellation);
                await apps.Save(started, cancellation);
                if (started.Error is not null)
                {
                    throw new PortalException($"The settings were saved, but the app did not start. {started.Error}");
                }
            }
        }, cancellation);

    /// <inheritdoc />
    public async Task SetSubdomain(string id, string subdomain, CancellationToken cancellation = default)
    {
        await naming.WaitAsync(cancellation);
        try
        {
            await Locked(id, async app => await apps.Save(app with { Subdomain = await Unused(subdomain, id, cancellation) }, cancellation), cancellation);
        }
        finally
        {
            naming.Release();
        }
    }

    /// <inheritdoc />
    public Task SetSender(string id, string? name, string? address, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            name = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
            address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
            if (name is not null && (name.Length > 80 || name.Any(char.IsControl)) || address is not null && !EmailAddress.IsValid(address))
            {
                throw new PortalException("The sender needs a one-line name and an email address.");
            }

            await apps.Save(app with { SenderName = name, SenderAddress = address }, cancellation);
        }, cancellation);

    /// <inheritdoc />
    public Task CheckForUpdate(string id, CancellationToken cancellation = default)
        => Locked(id, async app =>
        {
            ReleaseInfo? release = await releases.Latest(app.Repository, cancellation);
            await apps.Save(app with { LatestVersion = release?.Version }, cancellation);
        }, cancellation);

    /// <inheritdoc />
    public async Task CheckForUpdates(CancellationToken cancellation = default)
    {
        foreach (AppRecord app in await apps.List(cancellation))
        {
            try
            {
                await CheckForUpdate(app.Id, cancellation);
            }
            catch (PortalException exception)
            {
                logger.LogWarning("Looking for a release of {Id} failed: {Reason}", app.Id, exception.Message);
            }
        }
    }

    /// <inheritdoc />
    public async Task Reconcile(CancellationToken cancellation = default)
    {
        foreach (AppRecord app in await apps.List(cancellation))
        {
            try
            {
                if (app.IsEnabled && await runner.State(app.Id, cancellation) is AppState.Stopped or AppState.Failed)
                {
                    await Locked(app.Id, current => Launch(current, cancellation), cancellation);
                }
                else if (!app.IsEnabled)
                {
                    await runner.Stop(app.Id, cancellation);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "App {Id} could not be started.", app.Id);
            }
        }
    }

    /// <inheritdoc />
    public Task<AppState> State(string id, CancellationToken cancellation = default)
        => runner.State(id, cancellation);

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

    /// <inheritdoc />
    public async Task TrimLogs(CancellationToken cancellation = default)
    {
        foreach (AppRecord app in await apps.List(cancellation))
        {
            string path = folders.Log(app.Id);
            if (File.Exists(path) && new FileInfo(path).Length > logSize)
            {
                File.Copy(path, $"{path}.1", true);

                // Emptied in place: the app's output stays attached to this file.
                await using FileStream stream = new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                stream.SetLength(0);
            }
        }
    }

    private async Task Launch(AppRecord app, CancellationToken cancellation)
    {
        Directory.CreateDirectory(folders.Data(app.Id));
        Directory.CreateDirectory(config.RuntimeFolder!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        IReadOnlyDictionary<string, string> saved = await apps.Settings(app.Id, cancellation);
        Dictionary<string, string> settings = app.Manifest.Settings.ToDictionary(setting => setting.Id, setting => saved.GetValueOrDefault(setting.Id, setting.Default));
        await folders.WritePrivate(folders.Settings(app.Id), JsonSerializer.Serialize(new Dictionary<string, object> { ["Settings"] = settings }), cancellation);

        string key = Secrets.New();
        await apps.SetKey(app.Id, key, cancellation);
        string release = folders.Release(app.Id, app.Version);
        await runner.Start(
            new AppLaunch
            {
                Id = app.Id,
                Dotnet = package.Dotnet,
                Entry = Path.Combine(release, app.Manifest.Entry),
                Folder = release,
                LogFile = folders.Log(app.Id),
                VariablesFile = folders.Environment(app.Id),
                Variables = new Dictionary<string, string>
                {
                    ["ASPNETCORE_ENVIRONMENT"] = "Production",
                    ["DOTNET_ENVIRONMENT"] = "Production",
                    ["PORTAL_APP_ID"] = app.Id,
                    ["PORTAL_SOCKET"] = folders.Socket(app.Id),
                    ["PORTAL_API_SOCKET"] = folders.ApiSocket,
                    ["PORTAL_API_KEY"] = key,
                    ["PORTAL_DATA"] = folders.Data(app.Id),
                    ["PORTAL_SETTINGS"] = folders.Settings(app.Id),
                },
            },
            cancellation);
        clients.Reset(app.Id);
    }

    // Starts the app and waits for it to answer; the outcome is in the returned record.
    private async Task<AppRecord> Run(AppRecord app, CancellationToken cancellation)
    {
        try
        {
            await runner.Stop(app.Id, cancellation);
            Remove(folders.Socket(app.Id));
            await Launch(app, cancellation);
            HealthReport report = await probe.Wait(app.Id, cancellation);
            return app with { SdkVersion = report.Sdk, Error = null };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "App {Id} did not start.", app.Id);
            return app with { Error = exception.Message };
        }
    }

    // An update is tried out even on a stopped app, which is then stopped again.
    private async Task StopIfDisabled(AppRecord app, CancellationToken cancellation)
    {
        if (!app.IsEnabled)
        {
            await runner.Stop(app.Id, cancellation);
        }
    }

    private async Task Locked(string id, Func<AppRecord, Task> action, CancellationToken cancellation)
    {
        SemaphoreSlim gate = locks.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellation);
        try
        {
            await action(await apps.Find(id, cancellation) ?? throw new PortalException("That app is not installed."));
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<string> Unused(string subdomain, string? owner, CancellationToken cancellation)
    {
        string name = subdomain.Trim().ToLowerInvariant();
        if (!Subdomain.IsValid(name))
        {
            throw new PortalException("A subdomain has up to 63 letters, digits and hyphens, and does not start or end with a hyphen.");
        }

        if (name == config.PortalSubdomain || await apps.FindBySubdomain(name, cancellation) is { } other && other.Id != owner)
        {
            throw new PortalException($"{config.Host(name)} is already in use.");
        }

        return name;
    }

    private void Place(string staging, string target)
    {
        Discard(target);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Directory.Move(staging, target);
    }

    // Unlike File.Delete, also fine when the folder around the file is not there.
    private void Remove(string file)
    {
        if (File.Exists(file))
        {
            File.Delete(file);
        }
    }

    private void Discard(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }
}
