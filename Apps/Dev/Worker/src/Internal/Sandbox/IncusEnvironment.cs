namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A change's container, with its copy mounted on this computer for the AI's file tools.
/// </summary>
/// <param name="machine">The virtual machine.</param>
/// <param name="mount">The copy mounted here.</param>
/// <param name="incus">The virtual machine's names.</param>
/// <param name="container">The change's container.</param>
/// <param name="server">The container serving the files.</param>
/// <param name="problem">What setting up said when it failed.</param>
/// <param name="hold">The memory a command waits for.</param>
/// <param name="running">Counts a command while it runs.</param>
internal sealed class IncusEnvironment(IMachine machine, IFileMount mount, IIncus incus, string container, string server, string? problem, Func<long> hold, Action<Process> running) : IWorkEnvironment
{
    // Killing the incus client leaves the program in the container running, so a watcher that outlives the client kills what carries the command's mark, unless the command ended itself.
    private readonly string tether = """
        run=$1; container=$2; incus=$3; instance=$4; shift 4
        ( ( while kill -0 $$ 2>/dev/null; do sleep 1; done
          "$incus" exec "$instance" -T --user 1000 --group 1000 --env HOME=/home/dev --env XDG_RUNTIME_DIR=/run/user/1000 -- podman exec "$container" sh -c '[ -f "/tmp/.dev-$1" ] || exit 0; for folder in /proc/[0-9]*; do if grep -qz "^DEV_RUN=$1$" "$folder/environ" 2>/dev/null; then kill -9 "${folder#/proc/}" 2>/dev/null; fi; done; rm -f "/tmp/.dev-$1"' sh "$run" ) </dev/null >/dev/null 2>&1 & )
        exec "$incus" "$@"
        """;

    private bool isDisposed;

    /// <inheritdoc />
    public string Folder => mount.Folder;

    /// <inheritdoc />
    public string Inside => "/work";

    /// <inheritdoc />
    public string? SetupProblem => problem;

    /// <inheritdoc />
    public Process Start(string workingFolder, string command)
    {
        string run = Guid.NewGuid().ToString("N");
        ProcessStartInfo placed = machine.Start(new MachineCommand
        {
            Arguments = ["podman", "exec", "-e", $"DEV_RUN={run}", "-e", $"DEV_HOLD_KB={hold()}", "-w", Map(workingFolder), container, "sh", "-c", "n=0; while [ \"$DEV_HOLD_KB\" -gt 0 ] && [ \"$(awk '/^MemAvailable:/{print $2}' /proc/meminfo)\" -lt \"$DEV_HOLD_KB\" ] && [ $n -lt 300 ]; do sleep 1; n=$((n+1)); done; touch \"/tmp/.dev-$DEV_RUN\"; /bin/sh -c \"$1\"; code=$?; rm -f \"/tmp/.dev-$DEV_RUN\"; exit $code", "sh", command]
        });
        ProcessStartInfo start = new("/bin/sh") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };

        foreach (string argument in (string[])["-c", tether, "sh", run, container, incus.Command, incus.Instance, .. placed.ArgumentList])
        {
            start.ArgumentList.Add(argument);
        }

        Process started = Process.Start(start) ?? throw new InvalidOperationException("The command could not be started.");
        running(started);
        return started;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (isDisposed)
        {
            return;
        }

        isDisposed = true;
        await mount.DisposeAsync();
        await machine.Run(new MachineCommand { Arguments = ["sh", "-c", "podman rm -f \"$1\" >/dev/null 2>&1; podman stop -t 2 \"$2\" >/dev/null 2>&1; true", "sh", server, container] }, CancellationToken.None);
    }

    // The folder the AI's tool names on this computer, or names itself, is the same folder in the container.
    private string Map(string folder)
    {
        string full = Path.IsPathRooted(folder) ? Path.TrimEndingDirectorySeparator(folder) : $"/work/{folder}";

        if (full == mount.Folder || full.StartsWith($"{mount.Folder}/", StringComparison.Ordinal))
        {
            return $"/work{full[mount.Folder.Length..]}";
        }

        return full;
    }
}
