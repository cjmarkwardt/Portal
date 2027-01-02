namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Makes the events that end a job.
/// </summary>
internal static class JobEvents
{
    extension(IJobContext context)
    {
        /// <summary>The event that ends a job.</summary>
        /// <param name="kind">How it ended.</param>
        /// <param name="text">What goes with it.</param>
        /// <returns>The event.</returns>
        public WorkerEvent End(WorkerEventKind kind, string text = "")
            => new() { Number = 0, JobId = context.Record.Id, Kind = kind, Text = text, IsUnprompted = context.Record is { Work: not null, IsPrompted: false } };

        /// <summary>The event that ends a job because of how the AI's run ended.</summary>
        /// <param name="outcome">How it ended.</param>
        /// <returns>The event.</returns>
        public WorkerEvent End(EngineOutcome outcome)
            => context.End(
                outcome.Kind switch
                {
                    EngineOutcomeKind.Paused => WorkerEventKind.Paused,
                    EngineOutcomeKind.LimitReached => WorkerEventKind.LimitReached,
                    EngineOutcomeKind.Failed => WorkerEventKind.Failed,
                    _ => WorkerEventKind.Completed
                },
                outcome.Text) with
            { ResetsAt = outcome.Kind == EngineOutcomeKind.LimitReached ? outcome.ResetsAt : null, Report = outcome.Report, IsUnavailable = outcome.IsUnavailable };
    }
}
