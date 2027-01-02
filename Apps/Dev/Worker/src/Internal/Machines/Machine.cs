namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A computer the worker keeps files on and runs commands on: this one, or Dev's virtual machine.
/// </summary>
internal interface IMachine
{
    /// <summary>Prepares a process of this computer that runs the command on the machine.</summary>
    /// <param name="command">The command.</param>
    /// <returns>What to start.</returns>
    ProcessStartInfo Start(MachineCommand command);

    /// <summary>Runs a command to its end.</summary>
    /// <param name="command">The command.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>How it ended.</returns>
    Task<CommandResult> Run(MachineCommand command, CancellationToken cancellation = default);
}

/// <summary>
/// This computer.
/// </summary>
/// <param name="processes">Runs processes.</param>
internal sealed class HostMachine(IProcessRunner processes) : IMachine
{
    /// <inheritdoc />
    public ProcessStartInfo Start(MachineCommand command)
    {
        ProcessStartInfo start = new(command.Arguments[0]) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };

        foreach (string argument in command.Arguments.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }

        if (command.Folder is not null)
        {
            start.WorkingDirectory = command.Folder;
        }

        foreach (KeyValuePair<string, string> variable in command.Environment.Concat(command.Secrets))
        {
            start.Environment[variable.Key] = variable.Value;
        }

        return start;
    }

    /// <inheritdoc />
    public Task<CommandResult> Run(MachineCommand command, CancellationToken cancellation = default)
        => processes.Run(Start(command), command.Input, command.Output, command.Written, command.IsWhole, cancellation);
}

/// <summary>
/// Shorthands for running commands on a machine.
/// </summary>
internal static class MachineExtensions
{
    extension(IMachine machine)
    {
        /// <summary>Runs a shell script with arguments, which it reads as <c>$1</c> and so on.</summary>
        /// <param name="script">The script.</param>
        /// <param name="arguments">Its arguments.</param>
        /// <param name="cancellation">Stops it.</param>
        /// <returns>What it wrote to standard output.</returns>
        /// <exception cref="WorkerException">It failed.</exception>
        public async Task<string> Shell(string script, IReadOnlyList<string> arguments, CancellationToken cancellation = default)
            => (await machine.Must(new MachineCommand { Arguments = ["sh", "-c", script, "sh", .. arguments] }, cancellation)).Output;

        /// <summary>Runs a command that must succeed.</summary>
        /// <param name="command">The command.</param>
        /// <param name="cancellation">Stops it.</param>
        /// <returns>How it ended.</returns>
        /// <exception cref="WorkerException">It failed.</exception>
        public async Task<CommandResult> Must(MachineCommand command, CancellationToken cancellation = default)
        {
            CommandResult result = await machine.Run(command, cancellation);
            return result.IsSuccess ? result : throw new WorkerException($"{command.Arguments[0]} failed: {result.Tail}");
        }

        /// <summary>Copies the files of a folder of the machine into a folder of this computer; links are left out, so none can lead elsewhere here.</summary>
        /// <param name="host">This computer.</param>
        /// <param name="source">The folder of the machine.</param>
        /// <param name="destination">The folder of this computer.</param>
        /// <param name="cancellation">Cancels the copy.</param>
        /// <returns>A task that completes once the files are there.</returns>
        public async Task Pull(IMachine host, string source, string destination, CancellationToken cancellation = default)
        {
            Directory.CreateDirectory(destination);
            await Pipe(
                machine,
                new MachineCommand { Arguments = ["sh", "-c", "cd \"$1\" && find . -type f -print0 | tar --null --no-recursion -cf - -T -", "sh", source] },
                host,
                new MachineCommand { Arguments = ["tar", "-xf", "-", "-C", destination] },
                cancellation);
        }

        /// <summary>Copies a folder of this computer into a folder of the machine, without git metadata.</summary>
        /// <param name="host">This computer.</param>
        /// <param name="source">The folder of this computer.</param>
        /// <param name="destination">The folder of the machine.</param>
        /// <param name="cancellation">Cancels the copy.</param>
        /// <returns>A task that completes once the files are there.</returns>
        public async Task Push(IMachine host, string source, string destination, CancellationToken cancellation = default)
        {
            await Pipe(
                host,
                new MachineCommand { Arguments = ["tar", "-cf", "-", "-C", source, "--exclude=.git", "."] },
                machine,
                new MachineCommand { Arguments = ["sh", "-c", "mkdir -p \"$1\" && tar -xf - -C \"$1\"", "sh", destination] },
                cancellation);
        }
    }

    // What one command writes is read by the other as it comes, so that nothing is written in between.
    private static async Task Pipe(IMachine from, MachineCommand writes, IMachine to, MachineCommand reads, CancellationToken cancellation)
    {
        Pipe pipe = new();
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);

        async Task Write()
        {
            await using Stream output = pipe.Writer.AsStream();
            await from.Must(writes with { Output = output }, stop.Token);
        }

        async Task Read()
        {
            await using Stream input = pipe.Reader.AsStream();
            await to.Must(reads with { Input = input }, stop.Token);
        }

        Task[] both = [Write(), Read()];
        Task first = await Task.WhenAny(both);

        if (!first.IsCompletedSuccessfully)
        {
            await stop.CancelAsync();
        }

        await Task.WhenAll(both).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await first;
        await Task.WhenAll(both);
    }
}
