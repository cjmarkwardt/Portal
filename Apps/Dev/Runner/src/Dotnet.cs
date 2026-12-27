namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The .NET SDK the runner runs on and runs scripts with, which it gets itself when there is none.
/// </summary>
internal interface IDotnet
{
    /// <summary>Gives the <c>dotnet</c> command of an SDK of .NET 10, installing one when needed.</summary>
    /// <param name="cancellation">Cancels the install.</param>
    /// <returns>The path of the command.</returns>
    Task<string> Sdk(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where things are.</param>
/// <param name="commands">Runs commands.</param>
/// <param name="http">Fetches Microsoft's install script.</param>
internal sealed class Dotnet(RunnerPaths paths, ICommands commands, HttpClient http) : IDotnet
{
    private readonly SemaphoreSlim gate = new(1, 1);

    private string? found;

    /// <inheritdoc />
    public async Task<string> Sdk(CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            if (found is not null)
            {
                return found;
            }

            string own = Path.Combine(paths.Root, "dotnet", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
            string? running = Environment.ProcessPath is { } path && Path.GetFileNameWithoutExtension(path) == "dotnet" ? path : null;
            foreach (string? candidate in (string?[])[own, running, "dotnet"])
            {
                if (candidate is not null && await HasSdk(candidate, cancellation))
                {
                    return found = candidate;
                }
            }

            string script = Path.Combine(paths.Root, OperatingSystem.IsWindows() ? "dotnet-install.ps1" : "dotnet-install.sh");
            await File.WriteAllBytesAsync(script, await http.GetByteArrayAsync($"https://dot.net/v1/{Path.GetFileName(script)}", cancellation), cancellation);
            string folder = Path.Combine(paths.Root, "dotnet");
            (int code, string output) = OperatingSystem.IsWindows()
                ? await commands.Run("powershell", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Channel", "10.0", "-InstallDir", folder], cancellation)
                : await commands.Run("bash", [script, "--channel", "10.0", "--install-dir", folder], cancellation);
            return code == 0 ? found = own : throw new IOException($"The .NET SDK could not be installed: {output.Trim()}");
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<bool> HasSdk(string command, CancellationToken cancellation)
    {
        (int code, string output) = await commands.Run(command, ["--list-sdks"], cancellation);
        return code == 0 && output.Split('\n').Any(line => line.StartsWith("10.", StringComparison.Ordinal));
    }
}
