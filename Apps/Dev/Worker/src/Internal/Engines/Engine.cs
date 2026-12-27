namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// An AI that can be worked with.
/// </summary>
internal interface IEngine : IAsyncDisposable
{
    /// <summary>Opens the conversation of a task.</summary>
    /// <param name="task">The task.</param>
    /// <param name="sink">Is told what happens.</param>
    /// <param name="cancellation">Cancels the opening.</param>
    /// <returns>The conversation, to dispose when the job ends.</returns>
    Task<IEngineSession> Open(EngineTask task, IEngineSink sink, CancellationToken cancellation = default);

    /// <summary>Gets the models a provider offers.</summary>
    /// <param name="provider">The provider.</param>
    /// <param name="apiKey">A key.</param>
    /// <param name="server">The model server of local models.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The models.</returns>
    Task<ModelList> Models(ProviderKind provider, string? apiKey, string? server, CancellationToken cancellation = default);

    /// <summary>Gets the usage windows of an engine's subscription.</summary>
    /// <param name="engine">The engine.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>The windows, none when the provider reports none.</returns>
    Task<EngineUsage> Usage(EngineSpec engine, CancellationToken cancellation = default);

    /// <summary>Deletes the conversations of a change.</summary>
    /// <param name="changeId">The change.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once they are gone.</returns>
    Task Forget(string changeId, CancellationToken cancellation = default);
}
