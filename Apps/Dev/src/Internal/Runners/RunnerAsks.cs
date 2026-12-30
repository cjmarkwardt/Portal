namespace Markwardt.Portal.Dev;

/// <summary>
/// Asking runners what only they know. Dev cannot reach a computer, so a question waits here until its runner, woken for
/// it, takes it and answers. Nothing of it is stored, as a question may carry an API key.
/// </summary>
internal interface IRunnerAsks
{
    /// <summary>Asks a runner and waits for its answer.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <param name="query">The question.</param>
    /// <param name="wait">How long to wait, or null for as long as a simple question takes.</param>
    /// <param name="cancellation">Stops waiting.</param>
    /// <returns>The answer, or one saying why there is none.</returns>
    Task<ReportAnswer> Ask(string runnerId, RunnerQuery query, TimeSpan? wait = null, CancellationToken cancellation = default);

    /// <summary>Takes the questions a runner has not been given yet.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <returns>The questions.</returns>
    IReadOnlyList<RunnerQuery> Take(string runnerId);

    /// <summary>Passes a runner's answer to whoever waits for it.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <param name="answer">The answer.</param>
    void Answer(string runnerId, ReportAnswer answer);
}

/// <inheritdoc />
/// <param name="link">Wakes the runner asked.</param>
/// <param name="time">The clock.</param>
internal sealed class RunnerAsks(IRunnerLink link, TimeProvider time) : IRunnerAsks
{
    private readonly TimeSpan answerWait = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<string, Question> questions = new();

    /// <inheritdoc />
    public async Task<ReportAnswer> Ask(string runnerId, RunnerQuery query, TimeSpan? wait = null, CancellationToken cancellation = default)
    {
        if (!link.IsOnline(runnerId))
        {
            return new() { QueryId = query.Id, Problem = $"{query.Place} is not online." };
        }

        Question question = new(runnerId, query);
        questions[query.Id] = question;
        link.Signal(runnerId);
        try
        {
            return await question.Answer.Task.WaitAsync(wait ?? answerWait, time, cancellation);
        }
        catch (TimeoutException)
        {
            return new() { QueryId = query.Id, Problem = $"{query.Place} did not answer." };
        }
        finally
        {
            questions.TryRemove(query.Id, out _);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RunnerQuery> Take(string runnerId)
        => [.. questions.Values.Where(question => question.RunnerId == runnerId && question.Take()).Select(question => question.Query)];

    /// <inheritdoc />
    public void Answer(string runnerId, ReportAnswer answer)
    {
        if (questions.TryGetValue(answer.QueryId, out Question? question) && question.RunnerId == runnerId)
        {
            question.Answer.TrySetResult(answer);
        }
    }

    private sealed class Question(string runnerId, RunnerQuery query)
    {
        private int taken;

        public string RunnerId => runnerId;

        public RunnerQuery Query => query;

        public TaskCompletionSource<ReportAnswer> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Take()
            => Interlocked.Exchange(ref taken, 1) == 0;
    }
}
