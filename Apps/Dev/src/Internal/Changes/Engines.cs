namespace Markwardt.Portal.Dev;

/// <summary>Engines and image engines: which there are and whether their runners are there.</summary>
internal interface IEngines
{
    /// <summary>One of the engines.</summary>
    /// <param name="engineId">The engine.</param>
    /// <returns>The engine, or nothing when there is no such one.</returns>
    EngineData? Find(string? engineId);

    /// <summary>One of the image engines.</summary>
    /// <param name="engineId">The image engine.</param>
    /// <returns>The image engine, or nothing when there is no such one.</returns>
    ImageEngineData? FindImages(string? engineId);

    /// <summary>Whether an engine can take work now, whatever its usage: its runner is there and it is signed in.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>Whether it can.</returns>
    bool IsReady(EngineData engine);

    /// <summary>Whether the runner of an engine can run a script now, whether or not the engine is signed in.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>Whether it can.</returns>
    bool IsReachable(EngineData engine);

    /// <summary>Whether an image engine can make images now, whatever its usage.</summary>
    /// <param name="engine">The image engine.</param>
    /// <returns>Whether it can.</returns>
    bool IsReady(ImageEngineData engine);

    /// <summary>Has an image engine leave models that OpenAI no longer offers for its newest, which its owner is told.</summary>
    /// <param name="engine">The image engine.</param>
    /// <param name="models">The models that are gone; those it does not name are passed over.</param>
    /// <remarks>Only within <see cref="IStore.Run{T}" />.</remarks>
    void GiveUp(ImageEngineData engine, IReadOnlyList<string> models);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="link">Says which runners are connected.</param>
/// <param name="people">Who may sign in, without which an engine's owner lends it to nothing.</param>
internal sealed class Engines(IStore store, IRunnerLink link, IPeople people) : IEngines
{
    /// <inheritdoc />
    public EngineData? Find(string? engineId)
        => store.Global.Engines.Find(engineId);

    /// <inheritdoc />
    public ImageEngineData? FindImages(string? engineId)
        => store.Global.ImageEngines.Find(engineId);

    /// <inheritdoc />
    public bool IsReady(EngineData engine)
        => !engine.IsUnready && IsReachable(engine);

    /// <inheritdoc />
    public bool IsReachable(EngineData engine)
        => (engine.OwnerId is null || people.Find(engine.OwnerId) is not null)
            && store.Global.Runners.Find(engine.ComputerId) is { IsIsolationReady: true, IsRemoved: false } runner && link.IsOnline(runner.Id);

    /// <inheritdoc />
    public bool IsReady(ImageEngineData engine)
        => !engine.IsUnready && !engine.LacksModels && (engine.OwnerId.Length == 0 || people.Find(engine.OwnerId) is not null)
            && store.Global.Runners.Find(engine.ComputerId) is { IsRemoved: false } runner && link.IsOnline(runner.Id);

    /// <inheritdoc />
    public void GiveUp(ImageEngineData engine, IReadOnlyList<string> models)
    {
        string[] gone = engine.IsLocal ? [] : [.. new[] { engine.FastModel, engine.StrongModel }.OfType<string>().Distinct().Where(models.Contains)];
        if (gone.Length > 0)
        {
            engine.FastModel = gone.Contains(engine.FastModel) ? null : engine.FastModel;
            engine.StrongModel = gone.Contains(engine.StrongModel) ? null : engine.StrongModel;
            engine.GoneModels = [.. engine.GoneModels.Union(gone)];
        }
    }
}
