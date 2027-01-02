namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A virtual machine reached through Incus, on which commands run as the user that owns Dev's files.
/// </summary>
/// <param name="processes">Runs processes.</param>
/// <param name="incus">The incus command.</param>
/// <param name="instance">The virtual machine.</param>
internal sealed class VirtualMachine(IProcessRunner processes, string incus, string instance) : IMachine
{
    /// <summary>The user and group in the machine that owns Dev's files and runs its containers.</summary>
    public static int User => 1000;

    /// <inheritdoc />
    public ProcessStartInfo Start(MachineCommand command)
    {
        ProcessStartInfo start = new(incus) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        List<string> arguments = ["exec", instance, "-T", "--user", $"{User}", "--group", $"{User}", "--cwd", command.Folder ?? "/home/dev"];
        Dictionary<string, string> environment = new()
        {
            ["HOME"] = "/home/dev",
            ["USER"] = "dev",
            ["PATH"] = "/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin",
            ["XDG_RUNTIME_DIR"] = $"/run/user/{User}",
            ["DBUS_SESSION_BUS_ADDRESS"] = $"unix:path=/run/user/{User}/bus"
        };

        foreach (KeyValuePair<string, string> variable in command.Environment)
        {
            environment[variable.Key] = variable.Value;
        }

        arguments.AddRange(environment.SelectMany(variable => (string[])["--env", $"{variable.Key}={variable.Value}"]));
        arguments.Add("--");

        if (command.Secrets.Count > 0)
        {
            arguments.AddRange(["/bin/sh", "-c", "eval \"$(cat)\"; exec \"$@\"", "sh"]);
        }

        arguments.AddRange(command.Arguments);

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }

    /// <inheritdoc />
    public async Task<CommandResult> Run(MachineCommand command, CancellationToken cancellation = default)
    {
        if (command.IsStoppable)
        {
            return await RunStoppable(command, cancellation);
        }

        if (command.Secrets.Count == 0)
        {
            return await processes.Run(Start(command), command.Input, command.Output, command.Written, command.IsWhole, cancellation);
        }

        using MemoryStream secrets = new(Encoding.UTF8.GetBytes(string.Concat(command.Secrets.Select(secret => $"export {secret.Key}={secret.Value.Quoted()}\n"))));
        return await processes.Run(Start(command), secrets, command.Output, command.Written, command.IsWhole, cancellation);
    }

    // Ending the incus client leaves the command running in the machine, so it runs as a unit that can be stopped.
    private async Task<CommandResult> RunStoppable(MachineCommand command, CancellationToken cancellation)
    {
        string unit = $"dev-{Guid.NewGuid():N}.service";
        List<string> arguments = ["systemd-run", "--user", "--wait", "--pipe", "--collect", "--quiet", "--expand-environment=no", $"--unit={unit}", $"--working-directory={command.Folder ?? "/home/dev"}"];
        arguments.AddRange(command.Environment.Select(variable => $"--setenv={variable.Key}={variable.Value}"));
        arguments.Add("--");
        arguments.AddRange(command.Arguments);

        try
        {
            return await processes.Run(Start(command with { Arguments = arguments }), command.Input, command.Output, command.Written, command.IsWhole, cancellation);
        }
        catch (OperationCanceledException)
        {
            await processes.Run(Start(new MachineCommand { Arguments = ["systemctl", "--user", "stop", unit] }), cancellation: CancellationToken.None);
            throw;
        }
    }
}
