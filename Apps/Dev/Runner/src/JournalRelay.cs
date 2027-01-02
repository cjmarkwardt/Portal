namespace Markwardt.Portal.Dev.Runner;

/// <summary>Takes what the AI of a job asks of journals to Dev, and the answer back to the local worker.</summary>
internal interface IJournalRelay
{
    /// <summary>Passes on one call.</summary>
    /// <param name="client">Talks to Dev.</param>
    /// <param name="jobId">The job.</param>
    /// <param name="call">What is asked.</param>
    /// <param name="cancellation">Ends it, as when the job has.</param>
    /// <returns>A task that completes once the worker has the answer.</returns>
    Task Pass(IDevClient client, string jobId, JournalCall call, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="worker">The local worker.</param>
internal sealed class JournalRelay(ILocalWorker worker) : IJournalRelay
{
    /// <inheritdoc />
    public async Task Pass(IDevClient client, string jobId, JournalCall call, CancellationToken cancellation = default)
    {
        JournalAnswer answer;
        try
        {
            answer = await client.Send(new UseJournal { JobId = jobId, Call = call }, cancellation);
        }
        catch (HttpRequestException exception)
        {
            answer = new() { Problem = exception.Message };
        }

        await worker.Send(new AnswerJournal { CallId = call.Id, Answer = answer }, cancellation);
    }
}
