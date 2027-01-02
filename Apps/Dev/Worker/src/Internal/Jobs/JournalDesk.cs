namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Passes what the AI asks of journals to whoever runs the worker, which asks Dev, and hands back the answers.
/// </summary>
internal interface IJournalDesk
{
    /// <summary>Asks and waits for the answer.</summary>
    /// <param name="jobId">The job whose AI asks.</param>
    /// <param name="call">What is asked.</param>
    /// <param name="cancellation">Cancels the wait.</param>
    /// <returns>The answer.</returns>
    Task<JournalAnswer> Ask(string jobId, JournalCall call, CancellationToken cancellation = default);

    /// <summary>Takes in an answer, which nobody may be waiting for any more.</summary>
    /// <param name="request">The answer.</param>
    void Answer(AnswerJournal request);
}

/// <inheritdoc />
/// <param name="events">Tells whoever runs the worker.</param>
internal sealed class JournalDesk(IEventLog events) : IJournalDesk
{
    private readonly ConcurrentDictionary<string, TaskCompletionSource<JournalAnswer>> asked = new();

    /// <inheritdoc />
    public async Task<JournalAnswer> Ask(string jobId, JournalCall call, CancellationToken cancellation = default)
    {
        TaskCompletionSource<JournalAnswer> waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
        asked[call.Id] = waiting;
        try
        {
            await events.Add(new WorkerEvent { Number = 0, JobId = jobId, Kind = WorkerEventKind.Journal, Journal = call });
            return await waiting.Task.WaitAsync(cancellation);
        }
        finally
        {
            asked.TryRemove(call.Id, out _);
        }
    }

    /// <inheritdoc />
    public void Answer(AnswerJournal request)
    {
        if (asked.TryGetValue(request.CallId, out TaskCompletionSource<JournalAnswer>? waiting))
        {
            waiting.TrySetResult(request.Answer);
        }
    }
}
