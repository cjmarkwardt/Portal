namespace Markwardt.Portal.Tests;

/// <summary>
/// The runner that Dev's module offers, run as a user's computer runs it, registered to someone and without
/// isolation and with a stand-in for the AI.
/// </summary>
internal sealed class DevRunner : IAsyncDisposable
{
    private readonly TempFolder folder = new();

    private Process? process;

    /// <summary>The registration.</summary>
    public string Id { get; private set; } = string.Empty;

    /// <summary>Installs the runner from Dev, registers it to a user and waits until it can take engines.</summary>
    /// <param name="dev">The portal with Dev.</param>
    /// <param name="user">Whose it is.</param>
    /// <returns>The runner, connected.</returns>
    public static async Task<DevRunner> Start(DevPortal dev, DevUser user)
    {
        DevRunner runner = new();
        try
        {
            await runner.Begin(dev, user);
            return runner;
        }
        catch
        {
            await runner.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (process is not null)
        {
            // Only the runner the test started, with the worker it started itself.
            process.Kill(true);
            await process.WaitForExitAsync();
            process.Dispose();
        }

        folder.Dispose();
    }

    private async Task Begin(DevPortal dev, DevUser user)
    {
        using Browser anonymous = dev.Portal.Browser();
        using (MemoryStream package = new(await anonymous.Http.GetByteArrayAsync($"{dev.Url}/{DevRoutes.RunnerDownload}linux")))
        {
            await ZipFile.ExtractToDirectoryAsync(package, folder.File("app"));
        }

        PairingCode pairing = await user.Send(new CreatePairing());
        PairRunner pair = new() { Code = pairing.Code, MachineId = "journey", ComputerName = "Laptop", Platform = "linux", IsIsolationReady = true };
        using HttpResponseMessage response = await anonymous.Http.PostAsJsonAsync($"{dev.Url}/{DevRoutes.Runner}{nameof(PairRunner)}", pair, DevJson.Options);
        response.EnsureSuccessStatusCode();
        PairResult paired = (await response.Content.ReadFromJsonAsync<PairResult>(DevJson.Options))!;
        Id = paired.ComputerId;

        string home = folder.File("home");
        Directory.CreateDirectory(home);
        await File.WriteAllTextAsync(
            Path.Combine(home, "config.json"),
            JsonSerializer.Serialize(new { url = dev.Url, machineId = "journey", registrations = new[] { new { id = paired.ComputerId, token = paired.Token } } }));

        // A runner with engines sets itself to run while signed out, which a test must not do to this computer.
        string tools = folder.File("tools");
        Directory.CreateDirectory(tools);
        await File.WriteAllTextAsync(Path.Combine(tools, "loginctl"), "#!/bin/sh\necho Linger=yes\n");
        File.SetUnixFileMode(Path.Combine(tools, "loginctl"), UnixFileMode.UserRead | UnixFileMode.UserExecute);

        ProcessStartInfo start = new("dotnet", [folder.File("app/dev-runner.dll"), "run"]) { RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["DEV_RUNNER_HOME"] = home;
        start.Environment["DEV_SANDBOX"] = "direct";
        start.Environment["DOTNET_STARTUP_HOOKS"] = Path.Combine(AppContext.BaseDirectory, "Markwardt.Portal.Dev.StandIn.dll");
        start.Environment["PATH"] = $"{tools}:{Environment.GetEnvironmentVariable("PATH")}";

        // The portal's names are only found on this computer by asking the portal's own port for them.
        start.Environment["http_proxy"] = $"http://127.0.0.1:{new Uri(dev.Url).Port}";
        StringBuilder log = new();
        process = Process.Start(start)!;
        process.OutputDataReceived += (_, line) => Keep(log, line.Data);
        process.ErrorDataReceived += (_, line) => Keep(log, line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        await user.Until(
            async () =>
            {
                Assert.False(process.HasExited, $"The runner ended.\n{Said(log)}");
                return (await user.Send(new GetRunners())).Runners.Any(found => found.Id == Id && found.IsOnline);
            },
            () => $"the runner to connect.\n{Said(log)}");
    }

    private static void Keep(StringBuilder log, string? line)
    {
        lock (log)
        {
            log.AppendLine(line);
        }
    }

    private static string Said(StringBuilder log)
    {
        lock (log)
        {
            return log.ToString();
        }
    }
}
