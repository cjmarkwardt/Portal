namespace Markwardt.Portal.Dev;

/// <summary>Has help chat questions answered in the background, so that no request waits for the AI.</summary>
internal interface IHelpDesk
{
    /// <summary>Whether a user's question is being answered.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="userId">The user.</param>
    /// <returns>Whether so.</returns>
    bool IsAnswering(string suiteId, string userId);

    /// <summary>Starts answering a question; only within <see cref="IStore.Run{T}" />, which the answer waits for.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="userId">The user who asks.</param>
    /// <param name="question">What the worker is asked.</param>
    void Answer(string suiteId, string userId, AskEngine question);

    /// <summary>Gives up a user's question, if one is being answered.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="userId">The user.</param>
    void Stop(string suiteId, string userId);

    /// <summary>Waits for the answers under way.</summary>
    /// <returns>A task that ends once they are kept.</returns>
    Task Settle();
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The worker.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
internal sealed class HelpDesk(IStore store, IWorkerClient worker, IEngineLimits limits, TimeProvider time, ILogger<HelpDesk> logger) : IHelpDesk, IDisposable
{
    private readonly TimeSpan patience = TimeSpan.FromMinutes(5);

    // Whoever takes an entry out of this is the one to dispose it.
    private readonly ConcurrentDictionary<(string SuiteId, string UserId), CancellationTokenSource> asked = new();

    private readonly ConcurrentDictionary<Task, bool> answering = new();

    private readonly CancellationTokenSource stopped = new();

    /// <inheritdoc />
    public bool IsAnswering(string suiteId, string userId)
        => asked.ContainsKey((suiteId, userId));

    /// <inheritdoc />
    public void Answer(string suiteId, string userId, AskEngine question)
    {
        CancellationTokenSource asking = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token);
        asking.CancelAfter(patience);
        CancellationToken cancellation = asking.Token;
        asked[(suiteId, userId)] = asking;
        Task task = Task.Run(() => Ask((suiteId, userId), question, asking, cancellation), CancellationToken.None);
        answering[task] = true;
        task.ContinueWith(done => answering.TryRemove(done, out _), TaskScheduler.Default);
    }

    /// <inheritdoc />
    public void Stop(string suiteId, string userId)
    {
        if (asked.TryRemove((suiteId, userId), out CancellationTokenSource? asking))
        {
            asking.Cancel();
            asking.Dispose();
        }
    }

    /// <inheritdoc />
    public Task Settle()
        => Task.WhenAll(answering.Keys);

    /// <inheritdoc />
    public void Dispose()
    {
        stopped.Cancel();
        stopped.Dispose();
    }

    private async Task Ask((string SuiteId, string UserId) chat, AskEngine question, CancellationTokenSource asking, CancellationToken cancellation = default)
    {
        KeyValuePair<(string SuiteId, string UserId), CancellationTokenSource> own = new(chat, asking);
        try
        {
            EngineAnswer? answer = null;
            string? problem;
            try
            {
                answer = await worker.Send(question, cancellation);
                problem = answer.Problem;
            }
            catch (OperationCanceledException)
            {
                problem = "The AI took too long to answer. Ask again.";
            }
            catch (DevException refused)
            {
                problem = refused.Message;
            }

            // The module is going away: the question stays unanswered.
            if (stopped.IsCancellationRequested)
            {
                return;
            }

            await store.Run(
                () =>
                {
                    if (store.Suite(chat.SuiteId) is not { } suite)
                    {
                        return;
                    }

                    if (answer is not null && suite.Data.Engines.FirstOrDefault(engine => engine.Id == question.Engine.EngineId) is { } used)
                    {
                        limits.Record(used, answer.Tokens, answer.Windows);
                    }

                    // A cleared chat no longer has the question this answers.
                    if (!asked.TryRemove(own))
                    {
                        return;
                    }

                    asking.Dispose();
                    if (suite.Help.Find(chat.UserId) is not { } kept)
                    {
                        return;
                    }

                    kept.Problem = problem;
                    if (problem is null)
                    {
                        kept.Messages.Add(new() { IsAnswer = true, Text = answer!.Text, Time = time.GetUtcNow() });
                    }
                },
                CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "A help question could not be answered.");
        }
        finally
        {
            if (asked.TryRemove(own))
            {
                asking.Dispose();
            }
        }
    }
}
