namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Tells Dev what a job is doing and prints, gathered so that a chatty script does not mean a request a line.
/// </summary>
internal interface IJobReporter : IAsyncDisposable
{
    /// <summary>Says what is being done, replacing what was said before.</summary>
    /// <param name="activity">What is being done.</param>
    /// <param name="percent">How far it is, when it can be told.</param>
    void Show(string activity, int? percent = null);

    /// <summary>Adds a line of output.</summary>
    /// <param name="line">The line.</param>
    void Write(string line);
}

/// <inheritdoc />
internal sealed class JobReporter : IJobReporter
{
    // Dev takes a run that says nothing for too long to be lost, and its refusal is how a stopped run is heard of.
    private readonly TimeSpan quietLimit = TimeSpan.FromSeconds(5);

    private readonly Stopwatch quiet = Stopwatch.StartNew();

    private readonly Lock gate = new();

    private readonly StringBuilder pending = new();

    private readonly CancellationTokenSource stopping = new();

    private readonly IDevClient client;

    private readonly string jobId;

    private readonly Action? refused;

    private readonly Task sending;

    private string? doing;

    private int? progress;

    private bool isNews;

    /// <summary>Starts sending for a job.</summary>
    /// <param name="client">Sends it.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="refused">Told that Dev no longer lets the job report.</param>
    public JobReporter(IDevClient client, string jobId, Action? refused = null)
    {
        this.client = client;
        this.jobId = jobId;
        this.refused = refused;
        sending = Run();
    }

    /// <inheritdoc />
    public void Show(string activity, int? percent = null)
    {
        lock (gate)
        {
            isNews |= activity != doing || percent != progress;
            doing = activity;
            progress = percent;
        }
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
        ReportJob report;
        lock (gate)
        {
            if (pending.Length == 0 && !isNews && quiet.Elapsed < quietLimit)
            {
                return;
            }

            report = new() { JobId = jobId, Output = pending.Length == 0 ? null : pending.ToString(), Activity = doing, Progress = progress };
            pending.Clear();
            isNews = false;
        }

        quiet.Restart();

        try
        {
            await client.Send(report);
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
        {
            refused?.Invoke();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            // Output lost to a dropped connection does not end the run; its result is sent separately.
            lock (gate)
            {
                isNews = true;
            }
        }
    }
}
