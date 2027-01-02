namespace Markwardt.Portal.Dev.Worker;

/// <summary>Asks engines questions that belong to no change.</summary>
internal interface IEngineAsker
{
    /// <summary>Asks a question and waits for the answer.</summary>
    /// <param name="request">The question.</param>
    /// <param name="cancellation">Gives the question up.</param>
    /// <returns>The answer.</returns>
    Task<EngineAnswer> Ask(AskEngine request, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="engine">The AI.</param>
/// <param name="events">Is told while a question waits.</param>
internal sealed class EngineAsker(IEngine engine, IEventLog events) : IEngineAsker
{
    /// <inheritdoc />
    public Task<EngineAnswer> Ask(AskEngine request, CancellationToken cancellation = default)
        => engine.Ask(
            new() { Kind = request.AllowsWeb ? EngineTaskKind.Help : EngineTaskKind.Question, Engine = request.Engine, Instructions = request.Instructions },
            request.Prompt,
            request.Shape,
            isWaiting => events.Tell(request.JobId, isWaiting),
            cancellation);
}

/// <summary>What whoever follows a question is told of it.</summary>
internal static class QuestionEvents
{
    extension(IEventLog events)
    {
        /// <summary>Tells that a question waits for the model, or that it no longer does.</summary>
        /// <param name="jobId">What the question is followed by, or null for one nobody follows.</param>
        /// <param name="isWaiting">Whether it waits.</param>
        public void Tell(string? jobId, bool isWaiting)
        {
            if (jobId is not null)
            {
                _ = events.Add(new WorkerEvent { Number = 0, JobId = jobId, Kind = isWaiting ? WorkerEventKind.Queued : WorkerEventKind.Started, Text = isWaiting ? "Waiting for the local model" : "" });
            }
        }
    }
}
