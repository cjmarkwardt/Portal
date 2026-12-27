namespace Markwardt.Portal.Dev;

/// <summary>The runner built into the module, and what installs it.</summary>
internal interface IRunnerDownloads
{
    /// <summary>The platforms the runner can be installed on.</summary>
    IReadOnlyList<string> Platforms { get; }

    /// <summary>A platform's package.</summary>
    /// <param name="platform">The platform.</param>
    /// <returns>The zip, or null if there is none.</returns>
    Stream? Open(string platform);

    /// <summary>A platform's install script.</summary>
    /// <param name="name">The script's name.</param>
    /// <returns>The script, or null if there is none of that name.</returns>
    Stream? Script(string name);

    /// <summary>The version of a platform's runner.</summary>
    /// <param name="platform">The platform.</param>
    /// <returns>The version, or empty if there is no package.</returns>
    string Version(string platform);
}

/// <inheritdoc />
internal sealed class RunnerDownloads : IRunnerDownloads
{
    private readonly Assembly assembly = typeof(RunnerDownloads).Assembly;
    private readonly ConcurrentDictionary<string, string> versions = new();

    /// <inheritdoc />
    public IReadOnlyList<string> Platforms => assembly.GetManifestResourceInfo("runner/package") is null ? [] : ["linux", "windows"];

    /// <inheritdoc />
    public Stream? Open(string platform)
        => platform is "linux" or "windows" ? assembly.GetManifestResourceStream("runner/package") : null;

    /// <inheritdoc />
    public Stream? Script(string name)
        => name is "install.sh" or "install.ps1" ? assembly.GetManifestResourceStream($"runner/{name}") : null;

    /// <inheritdoc />
    public string Version(string platform)
        => versions.GetOrAdd(platform, Read);

    private string Read(string platform)
    {
        using Stream? package = Open(platform);
        if (package is null)
        {
            return "";
        }

        using ZipArchive zip = new(package, ZipArchiveMode.Read);
        if (zip.GetEntry("dev-runner.dll") is not { } entry)
        {
            return "";
        }

        using MemoryStream copy = new();
        using (Stream content = entry.Open())
        {
            content.CopyTo(copy);
        }

        copy.Position = 0;
        using PEReader reader = new(copy);
        return reader.GetMetadataReader().GetAssemblyDefinition().Version.ToString(3);
    }
}
