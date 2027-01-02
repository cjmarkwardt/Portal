namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Has the runner start with the computer's session.
/// </summary>
internal interface IAutostart
{
    /// <summary>Writes the command that runs this version of the runner, for its user to give it others by; only on Linux.</summary>
    /// <param name="dotnet">The .NET program.</param>
    /// <param name="program">The runner.</param>
    /// <param name="cancellation">Cancels the operation.</param>
    /// <returns>Once written.</returns>
    Task WriteCommand(string dotnet, string program, CancellationToken cancellation = default);

    /// <summary>Registers and starts the runner, or restarts it with a new program.</summary>
    /// <param name="dotnet">The <c>dotnet</c> command.</param>
    /// <param name="program">The runner's assembly.</param>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>What to tell the user when it could not be registered, or null.</returns>
    Task<string?> Start(string dotnet, string program, CancellationToken cancellation = default);

    /// <summary>Stops the runner and takes it out of what starts.</summary>
    /// <param name="cancellation">Cancels the work.</param>
    /// <returns>A task that completes once done.</returns>
    Task Remove(CancellationToken cancellation = default);

    /// <summary>Has the runner start with the computer and go on while its user is signed out.</summary>
    /// <param name="cancellation">Cancels it.</param>
    /// <returns>Null, or the command an administrator of the computer runs for it.</returns>
    Task<string?> Linger(CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="commands">Runs commands.</param>
/// <param name="paths">Where things are.</param>
internal sealed class Autostart(ICommands commands, RunnerPaths paths) : IAutostart
{
    private readonly string unit = "dev-runner.service";

    private readonly string key = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";

    private string UnitFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "systemd", "user", unit);

    /// <inheritdoc />
    public async Task WriteCommand(string dotnet, string program, CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        string Quoted(string text)
            => $"'{text.Replace("'", "'\\''", StringComparison.Ordinal)}'";

        await File.WriteAllTextAsync(paths.Command, $"#!/bin/sh\nDEV_RUNNER_HOME={Quoted(paths.Root)} exec {Quoted(dotnet)} {Quoted(program)} \"$@\"\n", cancellation);
        File.SetUnixFileMode(paths.Command, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <inheritdoc />
    public async Task<string?> Start(string dotnet, string program, CancellationToken cancellation = default)
    {
        string manual = $"\"{dotnet}\" \"{program}\" run";
        if (OperatingSystem.IsWindows())
        {
            (int added, _) = await commands.Run("reg", ["add", key, "/v", "DevRunner", "/d", manual, "/f"], cancellation);
            Process.Start(new ProcessStartInfo(dotnet, [program, "run"]) { UseShellExecute = false, CreateNoWindow = true });
            return added == 0 ? null : $"It runs now, but will not start by itself. Run it with: {manual}";
        }

        Directory.CreateDirectory(Path.GetDirectoryName(UnitFile)!);
        await File.WriteAllTextAsync(
            UnitFile,
            $"""
            [Unit]
            Description=Dev runner

            [Service]
            ExecStart={manual}
            Environment="DEV_RUNNER_HOME={paths.Root}"
            Environment="PATH={Environment.GetEnvironmentVariable("PATH")}"
            Restart=always
            RestartSec=5

            [Install]
            WantedBy=default.target

            """,
            cancellation);
        foreach (string[] arguments in (string[][])[["daemon-reload"], ["enable", unit], ["restart", "--no-block", unit]])
        {
            (int code, string output) = await commands.Run("systemctl", ["--user", .. arguments], cancellation);
            if (code != 0)
            {
                return $"It could not be registered to start by itself ({output.Trim()}). Run it with: {manual}";
            }
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<string?> Linger(CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            return null;
        }

        string user = Environment.UserName;
        (int shown, string state) = await commands.Run("loginctl", ["show-user", user, "--property=Linger"], cancellation);
        if (shown == 0 && state.Contains("Linger=yes", StringComparison.Ordinal))
        {
            return null;
        }

        (int allowed, _) = await commands.Run("loginctl", ["--no-ask-password", "enable-linger", user], cancellation);
        if (allowed == 0)
        {
            return null;
        }

        (int raised, _) = await commands.Run("sudo", ["-n", "loginctl", "enable-linger", user], cancellation);
        return raised == 0 ? null : $"sudo loginctl enable-linger {user}";
    }

    /// <inheritdoc />
    public async Task Remove(CancellationToken cancellation = default)
    {
        if (OperatingSystem.IsWindows())
        {
            await commands.Run("reg", ["delete", key, "/v", "DevRunner", "/f"], cancellation);
            return;
        }

        await commands.Run("systemctl", ["--user", "disable", "--now", unit], cancellation);
        File.Delete(UnitFile);
        await commands.Run("systemctl", ["--user", "daemon-reload"], cancellation);
    }
}
