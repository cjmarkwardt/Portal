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
    /// <param name="told">Is told what the question waits for at the runner, or null once it no longer does.</param>
    /// <param name="cancellation">Stops waiting.</param>
    /// <returns>The answer, or one saying why there is none.</returns>
    Task<ReportAnswer> Ask(string runnerId, RunnerQuery query, TimeSpan? wait = null, Action<string?>? told = null, CancellationToken cancellation = default);

    /// <summary>Takes the questions a runner has not been given yet.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <param name="isCurrent">Whether it is of the version there is. One that is not is spared what it would misread, which is answered for it, and images wait until it is updated, as it could not hand them over.</param>
    /// <returns>The questions.</returns>
    IReadOnlyList<RunnerQuery> Take(string runnerId, bool isCurrent = true);

    /// <summary>Passes a runner's answer, or what the question waits for there, to whoever waits for it.</summary>
    /// <param name="runnerId">The registration.</param>
    /// <param name="answer">The answer.</param>
    /// <returns>The engine that answered a question given up, whose use nobody else counts, else null.</returns>
    string? Answer(string runnerId, ReportAnswer answer);
}

/// <inheritdoc />
/// <param name="link">Wakes the runner asked.</param>
/// <param name="time">The clock.</param>
internal sealed class RunnerAsks(IRunnerLink link, TimeProvider time) : IRunnerAsks
{
    private readonly TimeSpan answerWait = TimeSpan.FromSeconds(60);

    private readonly TimeSpan lateLimit = TimeSpan.FromHours(2);

    private readonly ConcurrentDictionary<string, Question> questions = new();

    // The engines of questions a runner was given and may still answer though nobody waits any more.
    private readonly ConcurrentDictionary<string, (string RunnerId, string EngineId, DateTimeOffset Since)> late = new();

    /// <inheritdoc />
    public async Task<ReportAnswer> Ask(string runnerId, RunnerQuery query, TimeSpan? wait = null, Action<string?>? told = null, CancellationToken cancellation = default)
    {
        if (!link.IsOnline(runnerId))
        {
            return new() { QueryId = query.Id, Problem = $"{query.Place} is not online." };
        }

        Question question = new(runnerId, query, told);
        questions[query.Id] = question;
        link.Signal(runnerId);
        try
        {
            return await question.Answer.Task.WaitAsync(wait ?? answerWait, time, cancellation);
        }
        catch (TimeoutException)
        {
            return new() { QueryId = query.Id, Problem = question.Activity is null ? $"{query.Place} did not answer." : $"The model on {query.Place} is busy. Ask again later." };
        }
        finally
        {
            questions.TryRemove(query.Id, out _);
            if (query.EngineId is { } engine && question.IsTaken && !question.Answer.Task.IsCompleted)
            {
                late[query.Id] = (runnerId, engine, time.GetUtcNow());
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<RunnerQuery> Take(string runnerId, bool isCurrent = true)
    {
        List<RunnerQuery> taken = [];
        foreach (Question question in questions.Values.Where(question => question.RunnerId == runnerId))
        {
            RunnerQuery query = question.Query;
            if (!isCurrent && IsNew(query))
            {
                question.Answer.TrySetResult(new() { QueryId = query.Id, Problem = $"The runner on {query.Place} is still to be updated. Try again shortly." });
            }
            else if ((isCurrent || query.Kind != RunnerQueryKind.Image) && question.Take())
            {
                taken.Add(query);
            }
        }

        return taken;
    }

    /// <inheritdoc />
    public string? Answer(string runnerId, ReportAnswer answer)
    {
        if (questions.TryGetValue(answer.QueryId, out Question? question) && question.RunnerId == runnerId)
        {
            if (answer.Activity is { } activity)
            {
                question.Tell(activity.Length > 0 ? activity : null);
            }
            else
            {
                question.Answer.TrySetResult(answer);
            }

            return null;
        }

        foreach ((string id, (_, _, DateTimeOffset since)) in late.Where(kept => kept.Value.Since < time.GetUtcNow() - lateLimit))
        {
            late.TryRemove(id, out _);
        }

        return answer.Activity is null && late.TryGetValue(answer.QueryId, out (string RunnerId, string EngineId, DateTimeOffset Since) given) && given.RunnerId == runnerId && late.TryRemove(answer.QueryId, out _)
            ? given.EngineId
            : null;
    }

    // A name it does not know would have it refuse all it was sent, its update included, and the rest it would leave out.
    private bool IsNew(RunnerQuery query)
        => query.Kind == RunnerQueryKind.Connectors || query.Provider == ProviderKind.Copilot || query.Address is not null || query.ContextTokens is not null || query.Model.IsGeneral || query.Effort.IsGeneral;

    private sealed class Question(string runnerId, RunnerQuery query, Action<string?>? told)
    {
        private int taken;

        public string RunnerId => runnerId;

        public RunnerQuery Query => query;

        public bool IsTaken => Volatile.Read(ref taken) == 1;

        public string? Activity { get; private set; }

        public TaskCompletionSource<ReportAnswer> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Take()
            => Interlocked.Exchange(ref taken, 1) == 0;

        public void Tell(string? activity)
        {
            Activity = activity;
            told?.Invoke(activity);
        }
    }
}
