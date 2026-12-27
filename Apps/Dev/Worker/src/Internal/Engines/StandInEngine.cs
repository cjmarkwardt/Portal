namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A scripted engine for tests: every line of a prompt that begins with a known word is carried out.
/// </summary>
/// <param name="files">Keeps the conversations.</param>
internal sealed class StandInEngine(IDataFiles files) : IEngine
{
    private readonly string model = "stand-in";

    /// <inheritdoc />
    public Task<IEngineSession> Open(EngineTask task, IEngineSink sink, CancellationToken cancellation = default)
        => Task.FromResult<IEngineSession>(new StandInSession(task, sink, files, $"standin/{task.ChangeId.AsId()}/{task.Engine.EngineId.AsId()}.json"));

    /// <inheritdoc />
    public Task<ModelList> Models(ProviderKind provider, string? apiKey, string? server, CancellationToken cancellation = default)
        => Task.FromResult(new ModelList { Models = [new ModelOption { Name = model, Efforts = ["low", "high"] }] });

    /// <inheritdoc />
    public Task<EngineUsage> Usage(EngineSpec engine, CancellationToken cancellation = default)
        => Task.FromResult(new EngineUsage());

    /// <inheritdoc />
    public Task Forget(string changeId, CancellationToken cancellation = default)
    {
        files.DeleteFolder($"standin/{changeId.AsId()}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;
}
