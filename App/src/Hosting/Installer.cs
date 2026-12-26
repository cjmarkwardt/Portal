namespace Markwardt.Portal;

/// <summary>
/// Sets the portal up for the account that runs it: the executable, the config, and a systemd unit that falls back after a bad update.
/// </summary>
internal sealed class Installer(ICommandRunner commands, TextWriter output)
{
    /// <summary>Gets the variable the unit sets, which tells the portal that systemd starts it again when it ends.</summary>
    public static string SupervisedVariable { get; } = "PORTAL_SUPERVISED";

    /// <summary>Gets the script that restores the previous version when an updated one did not start.</summary>
    public static string RecoverScript { get; } = $"""
        #!/bin/sh
        # Run before every start of the portal. An update leaves {PortalUpdater.PendingMarker}, which the new version removes once it is up.
        # Finding it a second time means that version never got that far, so the previous one is put back.
        cd "$(dirname "$0")" || exit 0
        # A version that was queued when the portal ended without shutting down, such as by a power cut, takes its place now.
        if [ -f {PortalUpdater.QueuedMarker} ] && [ -f {PortalInstallation.AssetName}.new ]; then
            cp -p {PortalInstallation.AssetName} {PortalInstallation.AssetName}.previous && rm -f {PortalUpdater.AttemptedMarker} \
                && mv -f {PortalUpdater.QueuedMarker} {PortalUpdater.PendingMarker} && mv -f {PortalInstallation.AssetName}.new {PortalInstallation.AssetName}
        fi
        [ -f {PortalUpdater.PendingMarker} ] || exit 0
        if [ -f {PortalUpdater.AttemptedMarker} ]; then
            [ -f {PortalInstallation.AssetName}.previous ] && mv -f {PortalInstallation.AssetName}.previous {PortalInstallation.AssetName}
            mv -f {PortalUpdater.PendingMarker} {PortalUpdater.FailedMarker}
            rm -f {PortalUpdater.AttemptedMarker}
        else
            touch {PortalUpdater.AttemptedMarker}
        fi

        """;

    /// <summary>Installs and starts the portal.</summary>
    public async Task Install(string executable, PortalConfig config, string configPath, string installFolder, string unitName, CancellationToken cancellation = default)
    {
        Directory.CreateDirectory(installFolder);
        string target = Path.Combine(installFolder, PortalInstallation.AssetName);
        if (Path.GetFullPath(executable) != Path.GetFullPath(target))
        {
            File.Copy(executable, $"{target}.new", true);
            File.Move($"{target}.new", target, true);
        }

        File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        await File.WriteAllTextAsync(Path.Combine(installFolder, "recover.sh"), RecoverScript, cancellation);

        Directory.CreateDirectory(config.UnitFolder);
        string socketName = Path.ChangeExtension(unitName, ".socket");
        await File.WriteAllTextAsync(Path.Combine(config.UnitFolder, unitName), Unit(installFolder, configPath, socketName), cancellation);
        await File.WriteAllTextAsync(Path.Combine(config.UnitFolder, socketName), Socket(config, System.Net.Sockets.Socket.OSSupportsIPv6), cancellation);
        bool runtime = System.Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } folder && config.UnitFolder.StartsWith(folder + "/", StringComparison.Ordinal);
        string[] enable = runtime ? ["enable", "--runtime", socketName, unitName] : ["enable", socketName, unitName];

        // A portal that is already running gives up its ports before systemd takes them.
        foreach (string[] arguments in (string[][])[["daemon-reload"], enable, ["stop", unitName], ["restart", socketName], ["restart", unitName]])
        {
            (int code, string text) = await commands.Run("systemctl", ["--user", .. arguments], cancellation);
            if (code != 0)
            {
                throw new PortalException($"systemctl {string.Join(' ', arguments)} failed: {text.Trim()}");
            }
        }

        await output.WriteLineAsync($"""
            Installed {target} and started {unitName}.
            Config: {configPath}
            Portal: {config.PortalUrl} (listening on 127.0.0.1:{config.Port})

            Next:
              1. Keep the account's services running without a login:  sudo loginctl enable-linger {System.Environment.UserName}
              2. Manage the portal in a browser on this computer:  {config.LocalUrl}
                 To manage it from outside too, invite a user there with the Admin role.
              3. Send *.{config.Domain} to http://localhost:{config.Port} (see the usage documentation for the tunnel).
            """);
    }

    /// <summary>Gets the unit of the sockets, which systemd holds while the portal restarts so that requests wait.</summary>
    public static string Socket(PortalConfig config, bool sixth)
    {
        string Listen(int port) => sixth ? $"ListenStream=127.0.0.1:{port}\nListenStream=[::1]:{port}" : $"ListenStream=127.0.0.1:{port}";
        return $"""
            [Unit]
            Description=Portal sockets

            [Socket]
            {Listen(config.Port)}
            {Listen(config.LocalPort)}

            [Install]
            WantedBy=sockets.target

            """.ReplaceLineEndings("\n");
    }

    private string Unit(string installFolder, string configPath, string socketName)
    {
        string Quote(string value) => $"\"{value.Replace("%", "%%").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "$$")}\"";
        return $"""
            [Unit]
            Description=Portal
            Requires={socketName}
            After=network-online.target {socketName}
            StartLimitIntervalSec=0

            [Service]
            Type=notify
            Environment={SupervisedVariable}=1
            ExecStartPre=/bin/sh {Quote(Path.Combine(installFolder, "recover.sh"))}
            ExecStart={Quote(Path.Combine(installFolder, PortalInstallation.AssetName))} serve --config {Quote(configPath)}
            Restart=always
            RestartSec=2
            TimeoutStartSec=90
            UMask=0077

            [Install]
            WantedBy=default.target

            """;
    }
}
