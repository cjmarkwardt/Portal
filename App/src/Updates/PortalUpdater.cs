namespace Markwardt.Portal;

/// <summary>
/// Updates the portal from the releases of its repository, keeping the previous version to fall back to.
/// </summary>
internal interface IPortalUpdater
{
    /// <summary>Gets the running version.</summary>
    string Version { get; }

    /// <summary>Gets a value indicating whether this portal can replace itself.</summary>
    bool CanUpdate { get; }

    /// <summary>Gets the newest version seen.</summary>
    Task<string?> Latest(CancellationToken cancellation = default);

    /// <summary>Gets why the last update was taken back, if it was.</summary>
    Task<string?> Failure(CancellationToken cancellation = default);

    /// <summary>Looks for a newer release.</summary>
    Task Check(CancellationToken cancellation = default);

    /// <summary>Gets the version that is downloaded and takes this one's place when the portal restarts.</summary>
    string? Queued { get; }

    /// <summary>Gets the executable of the queued version.</summary>
    string? QueuedExecutable { get; }

    /// <summary>Downloads the newest release, to be put in place when the portal restarts.</summary>
    Task Stage(CancellationToken cancellation = default);

    /// <summary>Drops the queued version.</summary>
    Task Cancel(CancellationToken cancellation = default);

    /// <summary>Puts the queued version in place and tells whether there was one.</summary>
    bool Apply();

    /// <summary>Records that an update before this version was undone, if one was.</summary>
    Task Started(CancellationToken cancellation = default);

    /// <summary>Gets a value indicating whether this version came with an update that can still be undone.</summary>
    bool IsUnconfirmed { get; }

    /// <summary>Gets a value indicating whether ending the process now gets the version before back.</summary>
    bool CanUndo { get; }

    /// <summary>Notes what the version before is to report, should the update be undone.</summary>
    Task Note(string reason, CancellationToken cancellation = default);

    /// <summary>Makes this version the one that stays.</summary>
    void Confirm();

    /// <summary>Says that the portal is being stopped before the update was confirmed, which is no failure of it.</summary>
    void Interrupted();
}

/// <inheritdoc />
internal sealed class PortalUpdater(IReleaseSource releases, ISettingsStore settings, PortalInstallation installation, PortalConfig config) : IPortalUpdater
{
    private readonly SemaphoreSlim updating = new(1, 1);

    private readonly string latestSetting = "update.latest";

    private readonly string failureSetting = "update.failure";

    /// <inheritdoc />
    public string Version => installation.Version;

    /// <inheritdoc />
    public bool CanUpdate => installation.Executable is not null;

    /// <summary>Gets the marker of a downloaded version that waits for a restart.</summary>
    public static string QueuedMarker => "update.queued";

    /// <summary>Gets the marker of an update that has not yet started well.</summary>
    public static string PendingMarker => "update.pending";

    /// <summary>Gets the marker the fall back script leaves once it has seen an update start.</summary>
    public static string AttemptedMarker => "update.attempted";

    /// <summary>Gets the marker the fall back script leaves after taking an update back.</summary>
    public static string FailedMarker => "update.failed";

    /// <inheritdoc />
    public string? Queued
    {
        get
        {
            if (installation.Executable is not { } executable || !File.Exists($"{executable}.new"))
            {
                return null;
            }

            string marker = Marker(executable, QueuedMarker);
            return File.Exists(marker) ? File.ReadAllText(marker).Trim() : null;
        }
    }

    /// <inheritdoc />
    public string? QueuedExecutable => Queued is null ? null : $"{installation.Executable}.new";

    /// <inheritdoc />
    public Task<string?> Latest(CancellationToken cancellation = default)
        => settings.Get(latestSetting, cancellation);

    /// <inheritdoc />
    public Task<string?> Failure(CancellationToken cancellation = default)
        => settings.Get(failureSetting, cancellation);

    /// <inheritdoc />
    public async Task Check(CancellationToken cancellation = default)
    {
        ReleaseInfo? release = await releases.Latest(config.UpdateRepository, cancellation);
        await settings.Set(latestSetting, release?.Version, cancellation);
    }

    /// <inheritdoc />
    public bool IsUnconfirmed => installation.Executable is { } executable && File.Exists(Marker(executable, PendingMarker));

    /// <inheritdoc />
    public bool CanUndo => IsUnconfirmed && File.Exists(Marker(installation.Executable!, AttemptedMarker));

    /// <inheritdoc />
    public async Task Stage(CancellationToken cancellation = default)
    {
        string executable = installation.Executable ?? throw new PortalException("This portal does not run from an installed release, so it cannot update itself.");

        // Another update now would take the place of the version to fall back to.
        if (IsUnconfirmed)
        {
            throw new PortalException("The last update is still starting.");
        }

        await updating.WaitAsync(cancellation);
        try
        {
            ReleaseInfo release = await releases.Latest(config.UpdateRepository, cancellation) ?? throw new PortalException($"{config.UpdateRepository} has no release, or the portal cannot see it.");
            if (!ReleaseVersion.IsNewer(release.Version, installation.Version))
            {
                await settings.Set(latestSetting, release.Version, cancellation);
                throw new PortalException($"The portal is up to date at {installation.Version}.");
            }

            if (release.Version == Queued)
            {
                throw new PortalException($"Portal {release.Version} is already waiting for a restart.");
            }

            ReleaseAsset asset = release.Assets.FirstOrDefault(candidate => candidate.Name == PortalInstallation.AssetName)
                ?? throw new PortalException($"Release {release.Version} has no {PortalInstallation.AssetName} file.");
            string download = $"{executable}.download";
            await releases.Download(asset, download, cancellation);
            File.SetUnixFileMode(download, File.GetUnixFileMode(executable) | UnixFileMode.UserExecute);
            File.Delete(Marker(executable, QueuedMarker));
            File.Move(download, $"{executable}.new", true);
            await File.WriteAllTextAsync(Marker(executable, QueuedMarker), release.Version, cancellation);
            await settings.Set(latestSetting, release.Version, cancellation);
            await settings.Set(failureSetting, null, cancellation);
        }
        finally
        {
            updating.Release();
        }
    }

    /// <inheritdoc />
    public async Task Cancel(CancellationToken cancellation = default)
    {
        await updating.WaitAsync(cancellation);
        try
        {
            if (installation.Executable is { } executable)
            {
                File.Delete(Marker(executable, QueuedMarker));
                File.Delete($"{executable}.new");
            }
        }
        finally
        {
            updating.Release();
        }
    }

    /// <inheritdoc />
    public bool Apply()
    {
        if (Queued is not { } version || installation.Executable is not { } executable)
        {
            return false;
        }

        File.Copy(executable, $"{executable}.previous", true);
        File.Delete(Marker(executable, AttemptedMarker));
        File.WriteAllText(Marker(executable, PendingMarker), version);
        File.Move($"{executable}.new", executable, true);
        File.Delete(Marker(executable, QueuedMarker));
        return true;
    }

    /// <inheritdoc />
    public async Task Started(CancellationToken cancellation = default)
    {
        if (installation.Executable is not { } executable)
        {
            return;
        }

        string folder = Path.GetDirectoryName(executable)!;
        string failed = Path.Combine(folder, FailedMarker);
        if (File.Exists(failed))
        {
            string version = (await File.ReadAllTextAsync(failed, cancellation)).Trim();
            await settings.Set(failureSetting, $"Version {version} did not start, so the version before it was restored.", cancellation);
            File.Delete(failed);
        }
    }

    /// <inheritdoc />
    public async Task Note(string reason, CancellationToken cancellation = default)
    {
        if (IsUnconfirmed)
        {
            // The script that falls back renames this file to the one the version before reads the version from,
            // so the reason goes along with the version. Earlier portals show both as they are.
            string line = reason.ReplaceLineEndings(" ").Trim().TrimEnd('.');
            await File.WriteAllTextAsync(Marker(installation.Executable!, PendingMarker), $"{installation.Version} ({(line.Length > 400 ? $"{line[..400]}..." : line)})", cancellation);
        }
    }

    /// <inheritdoc />
    public void Confirm()
    {
        if (installation.Executable is { } executable)
        {
            File.Delete(Marker(executable, PendingMarker));
            File.Delete(Marker(executable, AttemptedMarker));
        }
    }

    /// <inheritdoc />
    public void Interrupted()
    {
        if (installation.Executable is { } executable)
        {
            File.Delete(Marker(executable, AttemptedMarker));
        }
    }

    private string Marker(string executable, string name)
        => Path.Combine(Path.GetDirectoryName(executable)!, name);
}
