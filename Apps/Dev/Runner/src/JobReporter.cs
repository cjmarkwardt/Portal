namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Sends what a job prints to Dev, gathered so that a chatty script does not mean a request a line.
/// </summary>
internal interface IJobReporter : IAsyncDisposable
{
    /// <summary>Adds a line of output.</summary>
    /// <param name="line">The line.</param>
    void Write(string line);
}

/// <inheritdoc />
internal sealed class JobReporter : IJobReporter
{
    // Dev takes a run that says nothing for too long to be lost.
    private readonly TimeSpan quietLimit = TimeSpan.FromSeconds(30);

    private readonly Stopwatch quiet = Stopwatch.StartNew();

    private readonly Lock gate = new();

    private readonly StringBuilder pending = new();

    private readonly CancellationTokenSource stopping = new();

    private readonly IDevClient client;

    private readonly string jobId;

    private readonly Task sending;

    /// <summary>Starts sending for a job.</summary>
    /// <param name="client">Sends it.</param>
    /// <param name="jobId">The job.</param>
    public JobReporter(IDevClient client, string jobId)
    {
        this.client = client;
        this.jobId = jobId;
        sending = Run();
    }

    /// <inheritdoc />
    public void Write(string line)
    {
        lock (gate)
        {
            // What a script prints beyond this between two sends is of no use to anyone reading.
            if (pending.Length < 200_000)
            {
                pending.AppendLine(line);
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await stopping.CancelAsync();
        await sending;
        await Flush();
        stopping.Dispose();
    }

    private async Task Run()
    {
        while (!stopping.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), stopping.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await Flush();
        }
    }

    private async Task Flush()
    {
        string output;
        lock (gate)
        {
            output = pending.ToString();
            pending.Clear();
        }

        if (output.Length == 0 && quiet.Elapsed < quietLimit)
        {
            return;
        }

        quiet.Restart();

        try
        {
            await client.Send(new ReportJob { JobId = jobId, Output = output.Length == 0 ? null : output });
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            // Output lost to a dropped connection does not end the run; its result is sent separately.
        }
    }
}
