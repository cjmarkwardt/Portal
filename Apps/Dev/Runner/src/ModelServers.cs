namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// The commands that start the model servers of this computer, by their addresses. They run as the computer's user, so
/// only that user sets them, with the runner's own command: nothing that Dev or its pages send reaches them.
/// </summary>
internal interface IModelServers
{
    /// <summary>Gives every command.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The commands by address.</returns>
    Task<IReadOnlyDictionary<string, string>> All(CancellationToken cancellation = default);

    /// <summary>Finds the command for a server.</summary>
    /// <param name="server">Its address as an engine has it, or nothing for the usual one.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The command, or nothing where there is none.</returns>
    Task<string?> Find(string? server, CancellationToken cancellation = default);

    /// <summary>Sets the command for a server.</summary>
    /// <param name="server">Its address.</param>
    /// <param name="command">The command line, or nothing to remove the one there is.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The address it is kept by.</returns>
    /// <exception cref="UriFormatException">That is not the address of a server.</exception>
    Task<string> Set(string server, string? command, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where they are kept.</param>
internal sealed class ModelServers(RunnerPaths paths) : IModelServers
{
    private readonly string usual = "http://localhost:11434";

    private SecretFile File => new(paths.ModelServers);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<string, string>> All(CancellationToken cancellation = default)
        => await File.Read<Dictionary<string, string>>(cancellation) ?? [];

    /// <inheritdoc />
    public async Task<string?> Find(string? server, CancellationToken cancellation = default)
        => Address(server ?? usual) is { } address ? (await All(cancellation)).GetValueOrDefault(address) : null;

    /// <inheritdoc />
    public async Task<string> Set(string server, string? command, CancellationToken cancellation = default)
    {
        string address = Address(server) ?? throw new UriFormatException("That is not the address of a model server, such as http://localhost:11434.");
        Dictionary<string, string> commands = new(await All(cancellation));
        commands.Remove(address);
        if (!string.IsNullOrWhiteSpace(command))
        {
            commands[address] = command.Trim();
        }

        await File.Write(commands, cancellation);
        return address;
    }

    // The same server is written with and without the version of its API, and by either name of this computer.
    private string? Address(string server)
        => Uri.TryCreate(server.Trim(), UriKind.Absolute, out Uri? address) && address.Scheme is "http" or "https"
            ? $"{address.Scheme}://{(address.Host is "127.0.0.1" or "[::1]" ? "localhost" : address.Host)}:{address.Port}"
            : null;
}
