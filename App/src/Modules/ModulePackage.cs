namespace Markwardt.Portal;

/// <summary>
/// The downloading and checking of the module of a release.
/// </summary>
internal interface IModulePackage
{
    /// <summary>Downloads the module of a release to a file and returns what it says about itself.</summary>
    Task<ModuleInfo> Fetch(ReleaseInfo release, string file, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModulePackage(IReleaseSource releases, IModuleFile files) : IModulePackage
{
    /// <inheritdoc />
    public async Task<ModuleInfo> Fetch(ReleaseInfo release, string file, CancellationToken cancellation = default)
    {
        ReleaseAsset asset = release.Assets.FirstOrDefault(candidate => candidate.Name == PortalProtocol.PackageAsset)
            ?? throw new PortalException($"Release {release.Version} has no {PortalProtocol.PackageAsset} file.");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await releases.Download(asset, file, cancellation);
        return files.Read(file);
    }
}
