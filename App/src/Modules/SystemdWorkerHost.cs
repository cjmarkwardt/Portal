namespace Markwardt.Portal;

/// <summary>
/// Runs each worker as a user unit of its own, so that what it is doing goes on while the portal restarts.
/// </summary>
internal sealed class SystemdWorkerHost(ICommandRunner commands, PortalConfig config) : IWorkerHost
{
    /// <inheritdoc />
    public async Task Start(WorkerSpec worker, CancellationToken cancellation = default)
    {
        string name = Name(worker.Id);
        string file = Path.Combine(config.UnitFolder, name);
        string text = Unit(worker);
        if (File.Exists(file) && await File.ReadAllTextAsync(file, cancellation) == text && (await commands.Run("systemctl", ["--user", "is-active", name], cancellation)).Code == 0)
        {
            return;
        }

        Directory.CreateDirectory(config.UnitFolder);
        await File.WriteAllTextAsync(file, text, cancellation);
        await Systemctl(["daemon-reload"], cancellation);
        await Systemctl(["enable", .. Runtime(), name], cancellation);
        await Systemctl(["restart", name], cancellation);
    }

    /// <inheritdoc />
    public async Task Stop(string id, CancellationToken cancellation = default)
    {
        if (File.Exists(Path.Combine(config.UnitFolder, Name(id))))
        {
            await Systemctl(["disable", "--now", .. Runtime(), Name(id)], cancellation);
        }
    }

    /// <inheritdoc />
    public async Task Remove(string id, CancellationToken cancellation = default)
    {
        string file = Path.Combine(config.UnitFolder, Name(id));
        if (File.Exists(file))
        {
            await Stop(id, cancellation);
            File.Delete(file);
            await Systemctl(["daemon-reload"], cancellation);
        }
    }

    /// <inheritdoc />
    public Task Shutdown(CancellationToken cancellation = default)
        => Task.CompletedTask;

    private string Name(string id)
        => $"portal-worker-{id}.service";

    private string[] Runtime()
        => System.Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } folder && config.UnitFolder.StartsWith($"{folder}/", StringComparison.Ordinal) ? ["--runtime"] : [];

    private async Task Systemctl(string[] arguments, CancellationToken cancellation)
    {
        (int code, string output) = await commands.Run("systemctl", ["--user", .. arguments], cancellation);
        if (code != 0)
        {
            throw new PortalException($"systemctl {string.Join(' ', arguments)} failed: {output.Trim()}");
        }
    }

    private string Unit(WorkerSpec worker)
    {
        string Value(string text) => text.Replace("%", "%%").Replace("\\", "\\\\").Replace("\"", "\\\"");
        string Argument(string text) => $"\"{Value(text).Replace("$", "$$")}\"";
        string variables = string.Join('\n', worker.Environment.Select(variable => $"Environment=\"{variable.Key}={Value(variable.Value)}\""));
        return $"""
            [Unit]
            Description=Portal worker of {worker.Id}
            StartLimitIntervalSec=0

            [Service]
            {variables}
            WorkingDirectory={worker.Data.Replace("%", "%%")}
            ExecStartPre=/bin/rm -f {Argument(worker.Socket)}
            ExecStart={Argument(worker.Runtime)} {Argument(worker.Program)}
            Restart=always
            RestartSec=2
            UMask=0077

            [Install]
            WantedBy=default.target

            """.ReplaceLineEndings("\n");
    }
}
