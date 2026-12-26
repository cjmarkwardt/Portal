namespace Markwardt.Portal;

/// <summary>
/// The modules that are released together with the portal.
/// </summary>
internal interface IBundle
{
    /// <summary>Gets the release of a version of the portal, or <see langword="null" /> when there is none.</summary>
    Task<ReleaseInfo?> Release(string version, CancellationToken cancellation = default);

    /// <summary>Lists the modules of the release of a version of the portal.</summary>
    Task<IReadOnlyList<BundledModule>> Modules(string version, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Bundle(IReleaseSource releases, PortalConfig config) : IBundle
{
    // A published release does not change, so it is asked for once.
    private readonly ConcurrentDictionary<string, ReleaseInfo> complete = new();

    /// <inheritdoc />
    public async Task<ReleaseInfo?> Release(string version, CancellationToken cancellation = default)
    {
        if (complete.TryGetValue(version, out ReleaseInfo? known))
        {
            return known;
        }

        ReleaseInfo? release = await releases.Tagged(config.UpdateRepository, version, cancellation);

        // The portal's own file is uploaded after the modules, so a release that has it has all of them.
        if (release?.Assets.Any(asset => asset.Name == PortalInstallation.AssetName) == true)
        {
            complete[version] = release;
        }

        return release;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BundledModule>> Modules(string version, CancellationToken cancellation = default)
        => [.. ((await Release(version, cancellation))?.Assets ?? [])
            .Where(asset => asset.Name.EndsWith(".dll", StringComparison.Ordinal))
            .Select(asset => new BundledModule { Id = Path.GetFileNameWithoutExtension(asset.Name), Name = string.IsNullOrWhiteSpace(asset.Label) ? Path.GetFileNameWithoutExtension(asset.Name) : asset.Label })
            .OrderBy(module => module.Name, StringComparer.OrdinalIgnoreCase)];
}
