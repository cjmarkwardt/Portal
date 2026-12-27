namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Runs commands of the computer.
/// </summary>
internal interface ICommands
{
    /// <summary>Runs a command to its end.</summary>
    /// <param name="command">The program.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="cancellation">Kills it.</param>
    /// <returns>The exit code, 127 when there is no such program, and what it printed.</returns>
    Task<(int ExitCode, string Output)> Run(string command, IReadOnlyList<string> arguments, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class Commands : ICommands
{
    /// <inheritdoc />
    public async Task<(int ExitCode, string Output)> Run(string command, IReadOnlyList<string> arguments, CancellationToken cancellation = default)
    {
        ProcessStartInfo start = new(command, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
        Process? process;
        try
        {
            process = Process.Start(start);
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            return (127, exception.Message);
        }

        using (process)
        {
            Task<string> output = process!.StandardOutput.ReadToEndAsync(cancellation);
            Task<string> error = process.StandardError.ReadToEndAsync(cancellation);
            try
            {
                await process.WaitForExitAsync(cancellation);
            }
            catch (OperationCanceledException)
            {
                process.Kill(true);
                throw;
            }

            return (process.ExitCode, await output + await error);
        }
    }
}
