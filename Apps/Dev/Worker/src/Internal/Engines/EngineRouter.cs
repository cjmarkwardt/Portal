namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Gives each request to the stand-in engine when it is what runs, and to Live AI otherwise.
/// </summary>
/// <param name="options">How the worker was started.</param>
/// <param name="live">The real engines.</param>
/// <param name="standIn">The scripted engine.</param>
internal sealed class EngineRouter(WorkerOptions options, IEngine live, IEngine standIn) : IEngine
{
    /// <inheritdoc />
    public Task<IEngineSession> Open(EngineTask task, IEngineSink sink, CancellationToken cancellation = default)
        => For(task.Engine.Provider).Open(task, sink, cancellation);

    /// <inheritdoc />
    public Task<ModelList> Models(ProviderKind provider, string? apiKey, string? server, CancellationToken cancellation = default)
        => For(provider).Models(provider, apiKey, server, cancellation);

    /// <inheritdoc />
    public Task<EngineUsage> Usage(EngineSpec engine, CancellationToken cancellation = default)
        => For(engine.Provider).Usage(engine, cancellation);

    /// <inheritdoc />
    public async Task Forget(string changeId, CancellationToken cancellation = default)
    {
        await live.Forget(changeId, cancellation);
        await standIn.Forget(changeId, cancellation);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await live.DisposeAsync();
        await standIn.DisposeAsync();
    }

    private IEngine For(ProviderKind provider)
        => options.IsStandIn ? standIn
            : provider == ProviderKind.StandIn ? throw new WorkerException("The stand-in engine is only there for tests.")
            : live;
}
