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
    /// <param name="leaf">The engine and settings that answer.</param>
    /// <param name="prompt">The question, with what came before it.</param>
    /// <param name="instructions">What the AI is told about its task.</param>
    void Answer(string suiteId, string userId, AgentLeaf leaf, string prompt, string instructions);

    /// <summary>Gives up a user's question, if one is being answered.</summary>
    /// <param name="suiteId">The suite.</param>
    /// <param name="userId">The user.</param>
    void Stop(string suiteId, string userId);

    /// <summary>Stops every answer under way.</summary>
    void StopAll();

    /// <summary>Waits for the answers under way.</summary>
    /// <returns>A task that ends once they are kept.</returns>
    Task Settle();
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="asks">Asks the engine's runner.</param>
/// <param name="limits">The engine limits.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
/// <param name="portal">Says when the module stops.</param>
internal sealed class HelpDesk(IStore store, IRunnerAsks asks, IEngineLimits limits, [FromKeyedServices(DevModule.Key)] IPortal portal, TimeProvider time, ILogger<HelpDesk> logger) : IHelpDesk, IDisposable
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
    public void Answer(string suiteId, string userId, AgentLeaf leaf, string prompt, string instructions)
    {
        CancellationToken stopping = portal.Stopping;
        CancellationTokenSource asking = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token, stopping);
        CancellationToken cancellation = asking.Token;
        asked[(suiteId, userId)] = asking;
        string runnerId = leaf.Engine.ComputerId!;
        RunnerQuery question = new()
        {
            Id = Ids.New(),
            Kind = RunnerQueryKind.Ask,
            Place = store.Global.Runners.Find(runnerId)?.Name ?? "The runner",
            Provider = leaf.Engine.Provider,
            EngineId = leaf.Engine.Id,
            SignInId = leaf.Engine.SignInId,
            Address = leaf.Engine.Address,
            Server = leaf.Engine.Server,
            IsOnePromptAtATime = leaf.Engine.IsOnePromptAtATime,
            ContextTokens = leaf.Engine.ContextTokens,
            Model = leaf.Model,
            Effort = leaf.Effort,
            Prompt = prompt,
            Instructions = instructions,
            AllowsWeb = true,
            Shape = AnswerShape.Of<HelpAnswer>(),
        };
        Task task = Task.Run(() => Ask((suiteId, userId), runnerId, question, asking, stopping, cancellation), CancellationToken.None);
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
    public void StopAll()
    {
        foreach ((string suiteId, string userId) in asked.Keys.ToList())
        {
            Stop(suiteId, userId);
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

    private void Told(KeyValuePair<(string SuiteId, string UserId), CancellationTokenSource> own, string? activity)
        => _ = store.Run(
            () =>
            {
                // Another question may have taken the place of this one since.
                if (asked.Contains(own) && store.Suite(own.Key.SuiteId)?.Help.Find(own.Key.UserId) is { } kept)
                {
                    kept.Activity = activity;
                }
            },
            CancellationToken.None);

    private async Task Ask((string SuiteId, string UserId) chat, string runnerId, RunnerQuery question, CancellationTokenSource asking, CancellationToken stopping, CancellationToken cancellation = default)
    {
        KeyValuePair<(string SuiteId, string UserId), CancellationTokenSource> own = new(chat, asking);
        try
        {
            ReportAnswer? answer = null;
            string? problem;
            try
            {
                answer = await asks.Ask(runnerId, question, patience, activity => Told(own, activity), cancellation);
                problem = answer.Problem;
            }
            catch (OperationCanceledException)
            {
                problem = "Stopped. Ask again.";
            }
            catch (DevException refused)
            {
                problem = refused.Message;
            }

            // The module is going away: the question stays unanswered.
            if (stopped.IsCancellationRequested || stopping.IsCancellationRequested)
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

                    if (answer is not null && store.Global.Engines.Find(question.EngineId) is { } used)
                    {
                        limits.Record(used, answer.Tokens, answer.Usage);
                        limits.Came(used, question.Model, answer.Model);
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

                    kept.Activity = null;
                    kept.Problem = problem;
                    if (problem is null)
                    {
                        kept.Messages.Add(new() { IsAnswer = true, Text = AnswerShape.Read<HelpAnswer>(answer!.Text)?.Answer ?? answer.Text ?? "", Time = time.GetUtcNow() });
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
