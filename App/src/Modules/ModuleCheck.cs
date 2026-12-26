namespace Markwardt.Portal;

/// <summary>
/// Test-loads modules in a process of their own, with the portal that is going to run them, so that what is running is not touched.
/// </summary>
internal interface IModuleCheck
{
    /// <summary>Tells which modules do not load.</summary>
    /// <param name="modules">The modules.</param>
    /// <param name="executable">The portal that is going to run them, or <see langword="null" /> for this one.</param>
    /// <param name="cancellation">Cancels the check.</param>
    /// <exception cref="PortalException">The check did not run.</exception>
    Task<IReadOnlyList<ModuleProblem>> Run(IReadOnlyList<ModuleToCheck> modules, string? executable, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ModuleCheck(ICommandRunner commands, IAppFolders folders, PortalInstallation installation, PortalConfig config) : IModuleCheck
{
    /// <summary>Gets the command of the executable that does the loading. Portals of different versions use it on each other, so it stays as it is.</summary>
    public static string Command { get; } = "check";

    /// <summary>Gets what starts the line of the output that holds the problems.</summary>
    public static string Marker { get; } = "portal-check:";

    /// <inheritdoc />
    public async Task<IReadOnlyList<ModuleProblem>> Run(IReadOnlyList<ModuleToCheck> modules, string? executable, CancellationToken cancellation = default)
    {
        if (modules.Count == 0)
        {
            return [];
        }

        // Settings can be secrets, so they go in a file rather than on the command line.
        Directory.CreateDirectory(Path.Combine(config.DataFolder, "staging"));
        string request = Path.Combine(config.DataFolder, "staging", $"check-{Guid.NewGuid():N}.json");
        await folders.WritePrivate(request, JsonSerializer.Serialize(modules, PortalProtocol.Json), cancellation);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(config.StartTimeoutSeconds + (10 * modules.Count)));
        try
        {
            (string file, string[] arguments) = (executable ?? installation.Executable) is { } portal
                ? (portal, (string[])[Command, request])
                : (Dotnet(), [Path.Combine(AppContext.BaseDirectory, $"{typeof(ModuleCheck).Assembly.GetName().Name}.dll"), Command, request]);
            (int code, string output) = await commands.Run(file, arguments, limit.Token);
            string? line = output.Split('\n').LastOrDefault(candidate => candidate.StartsWith(Marker, StringComparison.Ordinal));
            return code == 0 && line is not null
                ? JsonSerializer.Deserialize<ModuleProblem[]>(line[Marker.Length..], PortalProtocol.Json)!
                : throw new PortalException($"The modules could not be test-loaded: {output.Trim().Split('\n').LastOrDefault()}");
        }
        catch (OperationCanceledException exception) when (!cancellation.IsCancellationRequested)
        {
            throw new PortalException("Test-loading the modules took too long.", exception);
        }
        finally
        {
            File.Delete(request);
        }
    }

    private string Dotnet()
    {
        string path = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet"));
        return File.Exists(path) ? path : "dotnet";
    }
}
