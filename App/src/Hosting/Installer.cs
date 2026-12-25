namespace Markwardt.Portal;

/// <summary>
/// Sets the portal up for the account that runs it: the executable, the config, and a systemd unit that falls back after a bad update.
/// </summary>
internal sealed class Installer(ICommandRunner commands, TextWriter output)
{
    /// <summary>Gets the script that restores the previous version when an updated one did not start.</summary>
    public static string RecoverScript { get; } = $"""
        #!/bin/sh
        # Run before every start of the portal. An update leaves {PortalUpdater.PendingMarker}, which the new version removes once it is up.
        # Finding it a second time means that version never got that far, so the previous one is put back.
        cd "$(dirname "$0")" || exit 0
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
        await File.WriteAllTextAsync(Path.Combine(config.UnitFolder, unitName), Unit(installFolder, configPath), cancellation);
        bool runtime = System.Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } folder && config.UnitFolder.StartsWith(folder + "/", StringComparison.Ordinal);
        foreach (string[] arguments in (string[][])[["daemon-reload"], runtime ? ["enable", "--runtime", unitName] : ["enable", unitName], ["restart", unitName]])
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

    private string Unit(string installFolder, string configPath)
    {
        string Quote(string value) => $"\"{value.Replace("%", "%%").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("$", "$$")}\"";
        return $"""
            [Unit]
            Description=Portal
            After=network-online.target
            StartLimitIntervalSec=0

            [Service]
            Type=notify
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
