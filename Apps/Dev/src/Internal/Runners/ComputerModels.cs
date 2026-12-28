namespace Markwardt.Portal.Dev;

/// <summary>
/// Asking computers what their providers offer. Dev cannot reach a computer, so a question waits here until its runner
/// takes it with a poll and answers. Nothing of it is stored, as a question may carry an API key.
/// </summary>
internal interface IComputerModels
{
    /// <summary>Asks a computer and waits for its answer.</summary>
    /// <param name="computerId">The computer.</param>
    /// <param name="query">The question.</param>
    /// <param name="cancellation">Stops waiting.</param>
    /// <returns>The models, or why there are none.</returns>
    Task<ModelList> Ask(string computerId, ModelQuery query, CancellationToken cancellation = default);

    /// <summary>Takes the questions a computer has not been given yet.</summary>
    /// <param name="computerId">The computer.</param>
    /// <returns>The questions.</returns>
    IReadOnlyList<ModelQuery> Take(string computerId);

    /// <summary>Passes a computer's answer to whoever waits for it.</summary>
    /// <param name="computerId">The computer.</param>
    /// <param name="answer">The answer.</param>
    void Answer(string computerId, ReportModels answer);
}

/// <inheritdoc />
/// <param name="time">The clock.</param>
internal sealed class ComputerModels(TimeProvider time) : IComputerModels
{
    private readonly TimeSpan answerWait = TimeSpan.FromSeconds(45);

    private readonly ConcurrentDictionary<string, Question> questions = new();

    /// <inheritdoc />
    public async Task<ModelList> Ask(string computerId, ModelQuery query, CancellationToken cancellation = default)
    {
        Question question = new(computerId, query);
        questions[query.Id] = question;
        try
        {
            return await question.Answer.Task.WaitAsync(answerWait, time, cancellation);
        }
        catch (TimeoutException)
        {
            return new() { Problem = $"{query.Place} did not answer." };
        }
        finally
        {
            questions.TryRemove(query.Id, out _);
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ModelQuery> Take(string computerId)
        => [.. questions.Values.Where(question => question.ComputerId == computerId && question.Take()).Select(question => question.Query)];

    /// <inheritdoc />
    public void Answer(string computerId, ReportModels answer)
    {
        if (questions.TryGetValue(answer.QueryId, out Question? question) && question.ComputerId == computerId)
        {
            question.Answer.TrySetResult(answer.Models);
        }
    }

    private sealed class Question(string computerId, ModelQuery query)
    {
        private int taken;

        public string ComputerId => computerId;

        public ModelQuery Query => query;

        public TaskCompletionSource<ModelList> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Take()
            => Interlocked.Exchange(ref taken, 1) == 0;
    }
}
