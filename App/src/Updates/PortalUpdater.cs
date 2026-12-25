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

    /// <summary>Downloads the newest release, to be put in place when the portal has shut down.</summary>
    Task Stage(CancellationToken cancellation = default);

    /// <summary>Puts a downloaded release in place; does nothing when none was downloaded.</summary>
    void Apply();

    /// <summary>Records that this version started well, or that an update before it did not.</summary>
    Task Started(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class PortalUpdater(IReleaseSource releases, ISettingsStore settings, PortalInstallation installation, PortalConfig config) : IPortalUpdater
{
    private readonly SemaphoreSlim updating = new(1, 1);

    private readonly string latestSetting = "update.latest";

    private readonly string failureSetting = "update.failure";

    private string? staged;

    /// <inheritdoc />
    public string Version => installation.Version;

    /// <inheritdoc />
    public bool CanUpdate => installation.Executable is not null;

    /// <summary>Gets the marker of an update that has not yet started well.</summary>
    public static string PendingMarker => "update.pending";

    /// <summary>Gets the marker the fall back script leaves once it has seen an update start.</summary>
    public static string AttemptedMarker => "update.attempted";

    /// <summary>Gets the marker the fall back script leaves after taking an update back.</summary>
    public static string FailedMarker => "update.failed";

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
    public async Task Stage(CancellationToken cancellation = default)
    {
        string executable = installation.Executable ?? throw new PortalException("This portal does not run from an installed release, so it cannot update itself.");
        await updating.WaitAsync(cancellation);
        try
        {
            if (staged is not null)
            {
                throw new PortalException("The portal is already restarting with an update.");
            }

            ReleaseInfo release = await releases.Latest(config.UpdateRepository, cancellation) ?? throw new PortalException($"{config.UpdateRepository} has no release, or the portal cannot see it.");
            if (!ReleaseVersion.IsNewer(release.Version, installation.Version))
            {
                await settings.Set(latestSetting, release.Version, cancellation);
                throw new PortalException($"The portal is up to date at {installation.Version}.");
            }

            ReleaseAsset asset = release.Assets.FirstOrDefault(candidate => candidate.Name == PortalInstallation.AssetName)
                ?? throw new PortalException($"Release {release.Version} has no {PortalInstallation.AssetName} file.");
            string download = $"{executable}.new";
            await releases.Download(asset, download, cancellation);
            File.SetUnixFileMode(download, File.GetUnixFileMode(executable) | UnixFileMode.UserExecute);
            await settings.Set(latestSetting, release.Version, cancellation);
            await settings.Set(failureSetting, null, cancellation);
            staged = release.Version;
        }
        finally
        {
            updating.Release();
        }
    }

    /// <inheritdoc />
    public void Apply()
    {
        if (staged is null || installation.Executable is not { } executable)
        {
            return;
        }

        string folder = Path.GetDirectoryName(executable)!;
        File.Copy(executable, $"{executable}.previous", true);
        File.Delete(Path.Combine(folder, AttemptedMarker));
        File.WriteAllText(Path.Combine(folder, PendingMarker), staged);
        File.Move($"{executable}.new", executable, true);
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

        File.Delete(Path.Combine(folder, PendingMarker));
        File.Delete(Path.Combine(folder, AttemptedMarker));
    }
}
