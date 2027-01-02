namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// An AI that can be worked with.
/// </summary>
internal interface IEngine
{
    /// <summary>Opens the conversation of work on a change.</summary>
    /// <param name="task">The work.</param>
    /// <param name="sink">Is told what happens.</param>
    /// <param name="cancellation">Cancels the opening.</param>
    /// <returns>The conversation, to dispose when the job ends.</returns>
    Task<IEngineSession> Open(EngineTask task, IEngineSink sink, CancellationToken cancellation = default);

    /// <summary>Asks a question and waits for the answer, keeping the conversation only of a chat.</summary>
    /// <param name="task">What the question is asked for.</param>
    /// <param name="prompt">The question.</param>
    /// <param name="shape">The shape of the answer, or null for plain text.</param>
    /// <param name="waiting">Is told that the question waits for the model, or that it no longer does.</param>
    /// <param name="cancellation">Gives the question up.</param>
    /// <returns>The answer, with what it used.</returns>
    Task<EngineAnswer> Ask(EngineTask task, string prompt, AnswerShape? shape = null, Action<bool>? waiting = null, CancellationToken cancellation = default);

    /// <summary>Gets the models a provider offers.</summary>
    /// <param name="request">The provider and how to ask it.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The models, or why there are none.</returns>
    Task<ModelList> Models(ListProviderModels request, CancellationToken cancellation = default);

    /// <summary>Lists the services linked to an account.</summary>
    /// <param name="request">Whose.</param>
    /// <param name="cancellation">Cancels the listing.</param>
    /// <returns>The services, or why they could not be read.</returns>
    Task<ConnectorList> Connectors(ListConnectors request, CancellationToken cancellation = default);

    /// <summary>Gets the usage windows of an engine's subscription, which costs nothing of it.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The windows, none when the provider reports none.</returns>
    Task<EngineUsage> Usage(EngineSpec engine, CancellationToken cancellation = default);

    /// <summary>Deletes the conversations of a change or chat.</summary>
    /// <param name="changeId">The change or chat.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are gone.</returns>
    Task Forget(string changeId, CancellationToken cancellation = default);
}
