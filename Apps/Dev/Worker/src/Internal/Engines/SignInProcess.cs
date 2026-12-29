namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A provider's sign-in command while it waits for the person.
/// </summary>
internal interface ISignInProcess : IDisposable
{
    /// <summary>Gets a value indicating whether it has ended and all it printed is read.</summary>
    bool HasEnded { get; }

    /// <summary>Gets a value indicating whether it ended with success.</summary>
    bool Succeeded { get; }

    /// <summary>Gets what it printed so far.</summary>
    string Output { get; }

    /// <summary>Types a line into it.</summary>
    /// <param name="line">The line.</param>
    /// <param name="cancellation">Cancels the writing.</param>
    /// <returns>A task that completes once it is written.</returns>
    Task Send(string line, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class SignInProcess : ISignInProcess
{
    // Codex's one-time code holds for a quarter of an hour, and nobody is slower than that with Claude's.
    private readonly CancellationTokenSource expiry = new(TimeSpan.FromMinutes(16));

    private readonly Regex colors = new(@"\x1B\[[0-9;]*[A-Za-z]");

    private readonly Lock gate = new();

    private readonly StringBuilder output = new();

    private readonly Process process;

    private readonly Task reading;

    /// <summary>Starts the command.</summary>
    /// <param name="command">The command.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="variables">Variables that make it use a sign-in.</param>
    /// <exception cref="Win32Exception">There is no such command.</exception>
    public SignInProcess(string command, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string>? variables = null)
    {
        ProcessStartInfo start = new(command, arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };

        // The page is opened by whoever asked, not where the worker runs.
        start.Environment["BROWSER"] = "false";
        foreach ((string name, string value) in variables ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        process = Process.Start(start)!;
        reading = Task.WhenAll(Read(process.StandardOutput), Read(process.StandardError));
        expiry.Token.Register(Stop);
    }

    /// <inheritdoc />
    public bool HasEnded => process.HasExited && reading.IsCompleted;

    /// <inheritdoc />
    public bool Succeeded => HasEnded && process.ExitCode == 0;

    /// <inheritdoc />
    public string Output
    {
        get
        {
            lock (gate)
            {
                return colors.Replace(output.ToString(), string.Empty);
            }
        }
    }

    /// <inheritdoc />
    public async Task Send(string line, CancellationToken cancellation = default)
    {
        await process.StandardInput.WriteLineAsync(line.AsMemory(), cancellation);
        await process.StandardInput.FlushAsync(cancellation);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop();
        expiry.Dispose();
        process.Dispose();
    }

    private void Stop()
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(true);
            }
        }
        catch (InvalidOperationException)
        {
        }
    }

    // Read piece by piece, as a prompt ends without a new line.
    private async Task Read(StreamReader reader)
    {
        char[] buffer = new char[1024];
        try
        {
            int count;
            while ((count = await reader.ReadAsync(buffer)) > 0)
            {
                lock (gate)
                {
                    output.Append(buffer, 0, count);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
        }
    }
}
