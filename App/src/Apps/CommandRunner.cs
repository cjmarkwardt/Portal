namespace Markwardt.Portal;

/// <summary>
/// Runs a program and collects what it says.
/// </summary>
internal interface ICommandRunner
{
    /// <summary>Runs a program to its end.</summary>
    Task<(int Code, string Output)> Run(string file, IReadOnlyList<string> arguments, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class CommandRunner : ICommandRunner
{
    /// <inheritdoc />
    public async Task<(int Code, string Output)> Run(string file, IReadOnlyList<string> arguments, CancellationToken cancellation = default)
    {
        ProcessStartInfo start = new(file, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
        using Process process = Process.Start(start) ?? throw new InvalidOperationException($"{file} did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync(cancellation);
        Task<string> error = process.StandardError.ReadToEndAsync(cancellation);
        try
        {
            await process.WaitForExitAsync(cancellation);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        return (process.ExitCode, await output + await error);
    }
}
