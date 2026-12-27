namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The runner's commands: <c>install url code</c>, <c>run</c> and <c>uninstall</c>.
/// </summary>
/// <param name="paths">Where things are.</param>
/// <param name="output">Where to write.</param>
internal sealed class Cli(RunnerPaths paths, TextWriter output)
{
    /// <summary>Carries out a command.</summary>
    /// <param name="args">The command and its arguments.</param>
    /// <param name="cancellation">Stops a running runner.</param>
    /// <returns>The exit code.</returns>
    public async Task<int> Run(IReadOnlyList<string> args, CancellationToken cancellation = default)
    {
        Commands commands = new();
        Autostart autostart = new(commands, paths);
        using HttpClient http = new() { Timeout = TimeSpan.FromMinutes(30) };
        try
        {
            switch (args)
            {
                case ["install", var url, var code]:
                    await Install(http, commands, autostart, url, code, cancellation);
                    return 0;
                case ["run"]:
                    await Work(http, commands, autostart, cancellation);
                    return 0;
                case ["uninstall"]:
                    await autostart.Remove(cancellation);
                    File.Delete(paths.Config);
                    output.WriteLine("Uninstalled.");
                    return 0;
                default:
                    output.WriteLine("Usage: dev-runner install <address> <code> | run | uninstall");
                    return 2;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or JsonException or UriFormatException)
        {
            output.WriteLine(exception.Message);
            return 1;
        }
    }

    private async Task Install(HttpClient http, ICommands commands, IAutostart autostart, string url, string code, CancellationToken cancellation)
    {
        paths.Create();
        DevClient pairing = new(http, new RunnerConfig { Url = url, Token = string.Empty, ComputerId = string.Empty });
        PairResult paired = await pairing.Send(new PairRunner { Code = code, ComputerName = Environment.MachineName, Platform = OperatingSystem.IsWindows() ? "windows" : "linux" }, cancellation);
        await File.WriteAllTextAsync(paths.Config, JsonSerializer.Serialize(new RunnerConfig { Url = url, Token = paired.Token, ComputerId = paired.ComputerId }, DevJson.Options), cancellation);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(paths.Config, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        Dotnet dotnet = new(paths, commands, http);
        string program = Path.Combine(AppContext.BaseDirectory, "dev-runner.dll");
        if (!OperatingSystem.IsWindows())
        {
            await using LocalWorker worker = new(paths, dotnet);
            IsolationSetup setup = await worker.Send(new SetUpIsolation(), cancellation);
            output.WriteLine(setup.IsReady
                ? "Local engines can run here."
                : $"Local engines cannot run here yet; actions can.{(setup.ManualCommand is null ? string.Empty : $" Run once: {setup.ManualCommand}")}");
        }

        output.WriteLine(await autostart.Start(await dotnet.Sdk(cancellation), program, cancellation) ?? "Installed.");
    }

    private async Task Work(HttpClient http, ICommands commands, IAutostart autostart, CancellationToken cancellation)
    {
        paths.Create();
        if (!File.Exists(paths.Config))
        {
            throw new IOException("This runner is not installed.");
        }

        RunnerConfig config = JsonSerializer.Deserialize<RunnerConfig>(await File.ReadAllTextAsync(paths.Config, cancellation), DevJson.Options)!;
        DevClient client = new(http, config);
        Dotnet dotnet = new(paths, commands, http);
        await using LocalWorker worker = new(paths, dotnet);
        Agent agent = new(client, new CopyStore(paths, client), new ActionRunner(paths, client, dotnet), new WorkRunner(paths, client, worker), worker, new Updater(paths, client, dotnet, autostart), output);
        await agent.Run(cancellation);
    }
}
