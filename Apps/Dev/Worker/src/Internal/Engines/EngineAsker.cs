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
internal sealed class EngineAsker(IEngine engine) : IEngineAsker
{
    /// <inheritdoc />
    public async Task<EngineAnswer> Ask(AskEngine request, CancellationToken cancellation = default)
    {
        EngineTask task = new() { Kind = request.AllowsWeb ? EngineTaskKind.Help : EngineTaskKind.Question, ChangeId = Guid.NewGuid().ToString("n"), Engine = request.Engine, Instructions = request.Instructions };
        Tally tally = new();
        try
        {
            EngineOutcome outcome;
            await using (IEngineSession session = await engine.Open(task, tally, cancellation))
            {
                outcome = await session.Run(request.Prompt, [], cancellation);
            }

            bool isAnswered = outcome.Kind == EngineOutcomeKind.Completed;
            return new()
            {
                Text = isAnswered ? outcome.Text : "",
                Problem = isAnswered ? null
                    : outcome.Kind == EngineOutcomeKind.LimitReached ? "The text engine is at its usage limit."
                    : outcome.Text.Length > 0 ? outcome.Text : "The AI did not answer.",
                IsLimit = outcome.Kind == EngineOutcomeKind.LimitReached,
                Tokens = tally.Tokens,
                Windows = tally.Windows,
            };
        }
        finally
        {
            await engine.Forget(task.ChangeId, CancellationToken.None);
        }
    }

    private sealed class Tally : IEngineSink
    {
        public long Tokens { get; private set; }

        public IReadOnlyList<UsageWindow> Windows { get; private set; } = [];

        public Task<ImageAnswer> Image(ImageRequest request, CancellationToken cancellation = default)
            => Task.FromResult(new ImageAnswer { IsDone = true, Problem = "A question makes no images." });

        public void Accepted()
        {
        }

        public void Status(string text)
        {
        }

        public void Usage(long tokens, IReadOnlyList<UsageWindow> windows)
        {
            Tokens += tokens;
            if (windows.Count > 0)
            {
                Windows = windows;
            }
        }
    }
}
