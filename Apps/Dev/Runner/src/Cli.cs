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
                case ["install", var url]:
                    await Install(http, commands, autostart, url, cancellation);
                    return 0;
                case ["run"]:
                    await Work(http, commands, autostart, cancellation);
                    return 0;
                case ["uninstall"]:
                    await autostart.Remove(cancellation);
                    File.Delete(paths.Config);
                    Delete(paths.Accounts);
                    Delete(Path.Combine(paths.Worker, "sign-ins"));
                    output.WriteLine("Uninstalled.");
                    return 0;
                default:
                    output.WriteLine("Usage: dev-runner install <address> | run | uninstall");
                    return 2;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or JsonException or UriFormatException)
        {
            output.WriteLine(exception.Message);
            return 1;
        }
    }

    private async Task Install(HttpClient http, ICommands commands, IAutostart autostart, string url, CancellationToken cancellation = default)
    {
        paths.Create();
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? address) || address.Scheme is not ("http" or "https"))
        {
            throw new UriFormatException("That is not the address of Dev.");
        }

        // Installing again keeps what it is registered to, unless it is now for another Dev.
        await new ConfigStore(paths).Change(
            saved => new()
            {
                Url = url,
                MachineId = saved is { MachineId.Length: > 0 } ? saved.MachineId : Guid.NewGuid().ToString("N"),
                Registrations = saved?.Url.TrimEnd('/') == url.TrimEnd('/') ? saved.Registrations : [],
                Limits = saved?.Limits ?? new(),
            },
            cancellation);

        Dotnet dotnet = new(paths, commands, http);
        string program = Path.Combine(AppContext.BaseDirectory, "dev-runner.dll");
        if (!OperatingSystem.IsWindows())
        {
            await using LocalWorker worker = new(paths, dotnet);
            IsolationSetup setup = await worker.Send(new SetUpIsolation(), cancellation);

            // The virtual machine is prepared by this worker, which ends with the install.
            string? said = null;
            while (setup.IsBusy)
            {
                if (setup.Progress is { } progress && progress != said)
                {
                    said = progress;
                    output.WriteLine(progress);
                }

                await Task.Delay(TimeSpan.FromSeconds(2), cancellation);
                setup = await worker.Send(new CheckIsolation(), cancellation);
            }

            output.WriteLine(setup.IsReady
                ? "Local engines can run here."
                : $"Local engines cannot run here yet; actions can.{(setup.ManualCommand is null ? setup.Output is null ? string.Empty : $" {setup.Output}" : $" Run once: {setup.ManualCommand}")}");
        }

        output.WriteLine(await autostart.Start(await dotnet.Sdk(cancellation), program, cancellation) ?? "Installed. Open the Runner page of Dev on this computer.");
    }

    private async Task Work(HttpClient http, ICommands commands, IAutostart autostart, CancellationToken cancellation = default)
    {
        paths.Create();
        ConfigStore configs = new(paths);
        if (await configs.Read(cancellation) is not { } config)
        {
            throw new IOException("This runner is not installed.");
        }

        if (config.MachineId.Length == 0)
        {
            config = await configs.Change(saved => saved! with { MachineId = Guid.NewGuid().ToString("N") }, cancellation);
        }

        Dotnet dotnet = new(paths, commands, http);
        await using LocalWorker worker = new(paths, dotnet);
        AccountStore accounts = new(paths);
        DevClient Client(string token) => new(http, config.Url, token);
        Agent agent = new(
            paths,
            configs,
            Client,
            new CopyStore(paths),
            new ActionRunner(paths, dotnet),
            new WorkRunner(paths, worker, accounts),
            new EngineDesk(worker, accounts, output),
            new IsolationState(worker),
            worker,
            new Updater(paths, Client(string.Empty), dotnet, autostart),
            new LocalServer(config.Url, new LocalCallers(), DevRoutes.LocalPorts, output),
            output);
        await agent.Run(cancellation);
    }

    private void Delete(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }
}
