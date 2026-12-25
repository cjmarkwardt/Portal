namespace Markwardt.Portal;

/// <summary>
/// Runs each app as a unit of the account's systemd, so that apps go on when the portal restarts and start with the machine.
/// </summary>
internal sealed class SystemdRunner(ICommandRunner commands, PortalConfig config) : IAppRunner
{
    /// <inheritdoc />
    public async Task Start(AppLaunch launch, CancellationToken cancellation = default)
    {
        StringBuilder variables = new();
        foreach ((string name, string value) in launch.Variables)
        {
            variables.Append(name).Append("=\"").Append(value.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\"\n");
        }

        await Write(launch.VariablesFile, variables.ToString(), cancellation);
        Directory.CreateDirectory(config.UnitFolder);
        await File.WriteAllTextAsync(UnitPath(launch.Id), UnitText(launch), cancellation);
        await Must(cancellation, "daemon-reload");
        await Must(cancellation, [.. Enabling("enable"), Unit(launch.Id)]);
        await Must(cancellation, "restart", Unit(launch.Id));
    }

    /// <inheritdoc />
    public async Task Stop(string id, CancellationToken cancellation = default)
    {
        if (!File.Exists(UnitPath(id)))
        {
            return;
        }

        await Run(cancellation, [.. Enabling("disable"), Unit(id)]);
        await Must(cancellation, "stop", Unit(id));
        await Run(cancellation, "reset-failed", Unit(id));
    }

    /// <inheritdoc />
    public async Task Remove(string id, CancellationToken cancellation = default)
    {
        await Stop(id, cancellation);
        File.Delete(UnitPath(id));
        await Must(cancellation, "daemon-reload");
    }

    /// <inheritdoc />
    public async Task<AppState> State(string id, CancellationToken cancellation = default)
    {
        (int code, string output) = await Run(cancellation, "show", Unit(id), "--property=ActiveState", "--property=SubState");
        Dictionary<string, string> properties = output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0], parts => parts[1].Trim());
        string active = properties.GetValueOrDefault("ActiveState", string.Empty);
        return code != 0 ? AppState.Stopped
            : properties.GetValueOrDefault("SubState") == "auto-restart" ? AppState.Restarting
            : active is "active" or "reloading" ? AppState.Running
            : active == "failed" ? AppState.Failed
            : AppState.Stopped;
    }

    /// <summary>Writes the text of the unit of an app.</summary>
    public string UnitText(AppLaunch launch)
        => $"""
            [Unit]
            Description=Portal app {launch.Id}
            StartLimitIntervalSec=0

            [Service]
            WorkingDirectory={Escape(launch.Folder)}
            EnvironmentFile={Escape(launch.VariablesFile)}
            ExecStart={Quote(launch.Dotnet)} {Quote(launch.Entry)}
            Restart=always
            RestartSec=3
            UMask=0077
            StandardOutput=append:{Escape(launch.LogFile)}
            StandardError=append:{Escape(launch.LogFile)}

            [Install]
            WantedBy=default.target

            """;

    private async Task Write(string path, string content, CancellationToken cancellation)
    {
        FileStreamOptions options = new() { Mode = FileMode.Create, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite };
        await using StreamWriter writer = new(path, options);
        await writer.WriteAsync(content.AsMemory(), cancellation);
    }

    private string Unit(string id)
        => $"{config.UnitPrefix}{id}.service";

    private string UnitPath(string id)
        => Path.Combine(config.UnitFolder, Unit(id));

    // Units kept in the runtime folder are enabled there too, so nothing outlasts them.
    private IReadOnlyList<string> Enabling(string verb)
        => Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } runtime && config.UnitFolder.StartsWith(runtime + "/", StringComparison.Ordinal)
            ? [verb, "--runtime"]
            : [verb];

    private string Escape(string value)
        => value.Replace("%", "%%");

    private string Quote(string value)
        => $"\"{Escape(value).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "$$")}\"";

    private Task<(int Code, string Output)> Run(CancellationToken cancellation, params IReadOnlyList<string> arguments)
        => commands.Run("systemctl", ["--user", .. arguments], cancellation);

    private async Task Must(CancellationToken cancellation, params IReadOnlyList<string> arguments)
    {
        (int code, string output) = await Run(cancellation, arguments);
        if (code != 0)
        {
            throw new PortalException($"systemctl {string.Join(' ', arguments)} failed: {output.Trim()}");
        }
    }
}
