namespace Markwardt.Portal;

/// <summary>
/// The downloading, unpacking and checking of a release of an app.
/// </summary>
internal interface IAppPackage
{
    /// <summary>Unpacks the app of a release into an empty folder and returns its manifest, once everything about it was checked.</summary>
    Task<PortalManifest> Fetch(ReleaseInfo release, string folder, CancellationToken cancellation = default);

    /// <summary>Gets the <c>dotnet</c> command apps are run with.</summary>
    string Dotnet { get; }
}

/// <inheritdoc />
internal sealed class AppPackage(IReleaseSource releases, ICommandRunner commands, PortalConfig config) : IAppPackage
{
    private readonly long largest = 1024L * 1024 * 1024;

    /// <inheritdoc />
    public string Dotnet => config.DotnetPath ?? FindDotnet();

    /// <inheritdoc />
    public async Task<PortalManifest> Fetch(ReleaseInfo release, string folder, CancellationToken cancellation = default)
    {
        ReleaseAsset asset = release.Assets.FirstOrDefault(candidate => candidate.Name == PortalProtocol.PackageAsset)
            ?? throw new PortalException($"Release {release.Version} has no {PortalProtocol.PackageAsset} file.");
        Directory.CreateDirectory(folder);
        string archive = $"{folder}.zip";
        try
        {
            await releases.Download(asset, archive, cancellation);
            Unpack(archive, folder);
        }
        finally
        {
            File.Delete(archive);
        }

        string manifestPath = Path.Combine(folder, PortalProtocol.ManifestFile);
        if (!File.Exists(manifestPath))
        {
            throw new PortalException($"The package has no {PortalProtocol.ManifestFile} at its root.");
        }

        PortalManifest manifest;
        try
        {
            manifest = PortalManifest.Parse(await File.ReadAllTextAsync(manifestPath, cancellation));
        }
        catch (FormatException exception)
        {
            throw new PortalException(exception.Message, exception);
        }

        if (!File.Exists(Path.Combine(folder, manifest.Entry)))
        {
            throw new PortalException($"The package has no {manifest.Entry}.");
        }

        await CheckRuntime(folder, manifest, cancellation);
        return manifest;
    }

    private void Unpack(string archive, string folder)
    {
        try
        {
            using ZipArchive zip = ZipFile.OpenRead(archive);
            if (zip.Entries.Count > 20000 || zip.Entries.Sum(entry => entry.Length) > largest)
            {
                throw new PortalException("The package is too large.");
            }

            zip.ExtractToDirectory(folder);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            throw new PortalException($"The package could not be unpacked: {exception.Message}", exception);
        }
    }

    // Apps use the runtime of the machine, so a release that needs another one is refused before anything is replaced.
    private async Task CheckRuntime(string folder, PortalManifest manifest, CancellationToken cancellation)
    {
        string path = Path.Combine(folder, Path.ChangeExtension(manifest.Entry, ".runtimeconfig.json"));
        if (!File.Exists(path))
        {
            throw new PortalException($"The package has no {Path.GetFileName(path)}: publish the app, not its build output.");
        }

        List<(string Name, Version Version)> needed = [];
        try
        {
            using JsonDocument document = JsonDocument.Parse(await File.ReadAllTextAsync(path, cancellation));
            JsonElement options = document.RootElement.GetProperty("runtimeOptions");
            if (options.TryGetProperty("includedFrameworks", out _))
            {
                return;
            }

            IEnumerable<JsonElement> frameworks = options.TryGetProperty("frameworks", out JsonElement list) ? list.EnumerateArray() : [options.GetProperty("framework")];
            needed.AddRange(frameworks.Select(item => (item.GetProperty("name").GetString()!, Version.Parse(item.GetProperty("version").GetString()!.Split('-')[0]))));
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentException)
        {
            throw new PortalException($"{Path.GetFileName(path)} could not be read.", exception);
        }

        (int code, string output) = await commands.Run(Dotnet, ["--list-runtimes"], cancellation);
        if (code != 0)
        {
            throw new PortalException("The installed .NET runtimes could not be listed.");
        }

        List<(string Name, Version Version)> installed = [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split(' '))
            .Where(parts => parts.Length >= 2 && Version.TryParse(parts[1].Split('-')[0], out _))
            .Select(parts => (parts[0], Version.Parse(parts[1].Split('-')[0])))];
        foreach ((string name, Version version) in needed)
        {
            if (!installed.Any(runtime => runtime.Name == name && runtime.Version.Major == version.Major && runtime.Version >= version))
            {
                throw new PortalException($"The app needs {name} {version}, which is not installed on this machine.");
            }
        }
    }

    private string FindDotnet()
    {
        string root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        string path = Path.Combine(root, "dotnet");
        return File.Exists(path) ? path : "dotnet";
    }
}
