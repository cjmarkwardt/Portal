namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Runs processes of this computer.
/// </summary>
internal interface IProcessRunner
{
    /// <summary>Runs a process to its end, killing it and everything it started when cancelled.</summary>
    /// <param name="start">What to start.</param>
    /// <param name="input">What to write to standard input.</param>
    /// <param name="output">Where standard output goes.</param>
    /// <param name="written">Is given what it writes as it arrives.</param>
    /// <param name="isWhole">Whether all of standard output is kept, however long, rather than its end.</param>
    /// <param name="cancellation">Stops it.</param>
    /// <returns>How it ended.</returns>
    Task<CommandResult> Run(ProcessStartInfo start, Stream? input = null, Stream? output = null, Action<string>? written = null, bool isWhole = false, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class ProcessRunner : IProcessRunner
{
    private readonly int limit = 8 * 1024 * 1024;

    /// <inheritdoc />
    public async Task<CommandResult> Run(ProcessStartInfo start, Stream? input = null, Stream? output = null, Action<string>? written = null, bool isWhole = false, CancellationToken cancellation = default)
    {
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.UseShellExecute = false;
        using Process process = new() { StartInfo = start };

        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            return new CommandResult { ExitCode = 127, Error = $"{start.FileName} could not be started: {exception.Message}" };
        }

        using CancellationTokenSource abandoned = new();

        try
        {
            Task feeding = Feed(process, input, abandoned.Token);
            StringBuilder captured = new();
            Task reading = output is null ? Read(process.StandardOutput, captured, written, isWhole, abandoned.Token) : process.StandardOutput.BaseStream.CopyToAsync(output, abandoned.Token);
            StringBuilder errors = new();
            Task failing = Read(process.StandardError, errors, written, false, abandoned.Token);
            await process.WaitForExitAsync(cancellation);

            // A process it left behind may keep the pipes open, which must not keep the command from ending.
            Task drained = Task.WhenAll(feeding, reading, failing);
            await Task.WhenAny(drained, Task.Delay(TimeSpan.FromSeconds(10), cancellation));
            cancellation.ThrowIfCancellationRequested();
            if (drained.IsFaulted)
            {
                await drained;
            }

            return new CommandResult { ExitCode = process.ExitCode, Output = Text(captured), Error = Text(errors) };
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            throw;
        }
        finally
        {
            await abandoned.CancelAsync();
        }
    }

    private string Text(StringBuilder text)
    {
        lock (text)
        {
            return text.ToString();
        }
    }

    private void Kill(Process process)
    {
        try
        {
            process.Kill(true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
        }
    }

    private async Task Feed(Process process, Stream? input, CancellationToken cancellation)
    {
        try
        {
            if (input is not null)
            {
                await input.CopyToAsync(process.StandardInput.BaseStream, cancellation);
            }

            process.StandardInput.Close();
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    private async Task Read(StreamReader reader, StringBuilder into, Action<string>? written, bool isWhole, CancellationToken cancellation)
    {
        char[] buffer = new char[4096];

        try
        {
            while (await reader.ReadAsync(buffer, cancellation) is > 0 and int count)
            {
                string part = new(buffer, 0, count);
                written?.Invoke(part);

                lock (into)
                {
                    into.Append(part);

                    if (!isWhole && into.Length > limit)
                    {
                        into.Remove(0, into.Length - (limit / 2));
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }
}
