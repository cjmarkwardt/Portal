namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Installs the runner Dev offers in place of this one.
/// </summary>
internal interface IUpdater
{
    /// <summary>Gets this runner's version.</summary>
    string Version { get; }

    /// <summary>Installs another version and has it take over.</summary>
    /// <param name="version">The version Dev offers.</param>
    /// <param name="url">Where its package is.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>Whether another runner takes over, so this one is to end.</returns>
    Task<bool> Update(string version, string url, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="client">Fetches the package.</param>
/// <param name="dotnet">Gives the SDK.</param>
/// <param name="autostart">Starts the new one.</param>
internal sealed class Updater(RunnerPaths paths, IDevClient client, IDotnet dotnet, IAutostart autostart) : IUpdater
{
    private readonly HashSet<string> failed = [];

    /// <inheritdoc />
    public string Version { get; } = typeof(Updater).Assembly.GetName().Version!.ToString(3);

    /// <inheritdoc />
    public async Task<bool> Update(string version, string url, CancellationToken cancellation = default)
    {
        // Only an installed runner replaces itself, and a version that is not what it says is tried once.
        if (version == Version || failed.Contains(version) || !AppContext.BaseDirectory.StartsWith(paths.App, StringComparison.Ordinal)
            || !System.Version.TryParse(version, out System.Version? parsed))
        {
            return false;
        }

        string target = Path.Combine(paths.App, parsed.ToString());
        if (Path.GetFullPath(target) == Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar))
        {
            failed.Add(version);
            return false;
        }

        string package = Path.Combine(paths.Temporary, "package.zip");
        await client.Fetch(url, package, cancellation: cancellation);
        if (Directory.Exists(target))
        {
            Directory.Delete(target, true);
        }

        ZipFile.ExtractToDirectory(package, target);
        File.Delete(package);
        await autostart.Start(await dotnet.Sdk(cancellation), Path.Combine(target, "dev-runner.dll"), cancellation);
        return true;
    }
}
