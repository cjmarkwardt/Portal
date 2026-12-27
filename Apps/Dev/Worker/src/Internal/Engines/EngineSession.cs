namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One conversation with an AI, for the length of a job.
/// </summary>
internal interface IEngineSession : IAsyncDisposable
{
    /// <summary>Gives the AI a prompt and waits until it is done.</summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="attachments">Files given with it.</param>
    /// <param name="cancellation">Stops the work at once.</param>
    /// <returns>How it ended.</returns>
    Task<EngineOutcome> Run(string prompt, IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation = default);

    /// <summary>Joins a prompt to the work under way.</summary>
    /// <param name="text">The prompt.</param>
    /// <param name="attachments">Files given with it.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the AI has it.</returns>
    Task Send(string text, IReadOnlyList<JobAttachment> attachments, CancellationToken cancellation = default);

    /// <summary>Pauses the work, after which the run ends.</summary>
    /// <param name="hard">Whether to cut it off at once rather than ask the AI to stop.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the AI was told.</returns>
    Task Pause(bool hard, CancellationToken cancellation = default);
}
