namespace Markwardt.Portal.Dev;

/// <summary>
/// The engines a suite has: its own on the server, and the local engines of people added to it.
/// </summary>
internal interface IEngines
{
    /// <summary>One of a suite's engines.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="engineId">The engine.</param>
    /// <returns>The engine, or nothing when the suite has no such one.</returns>
    EngineData? Find(SuiteState suite, string? engineId);

    /// <summary>A suite's engines.</summary>
    /// <param name="suite">The suite.</param>
    /// <returns>The engines.</returns>
    IReadOnlyList<EngineData> Of(SuiteState suite);

    /// <summary>Whether an engine's machine is there to take work now.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>Whether it is.</returns>
    bool IsReady(EngineData engine);

    /// <summary>Removes a sign-in of the server once no engine uses it, after the change being made is saved.</summary>
    /// <param name="signIn">The sign-in an engine had.</param>
    void DropSignIn(string? signIn);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="worker">The server's worker, which keeps the sign-ins.</param>
/// <param name="link">Says which runners are connected.</param>
internal sealed class Engines(IStore store, IWorkerClient worker, IRunnerLink link) : IEngines
{
    /// <inheritdoc />
    public EngineData? Find(SuiteState suite, string? engineId)
        => suite.Data.Engines.FirstOrDefault(engine => engine.Id == engineId) ?? Local(suite, engineId);

    /// <inheritdoc />
    public IReadOnlyList<EngineData> Of(SuiteState suite)
        => [.. suite.Data.Engines, .. suite.Data.LocalEngines.Keys.Select(id => Local(suite, id)).OfType<EngineData>().OrderBy(engine => engine.Name)];

    /// <inheritdoc />
    public bool IsReady(EngineData engine)
        => !engine.NeedsKey && (!engine.IsLocal
            || (store.Global.Runners.Find(engine.ComputerId) is { IsIsolationReady: true, IsRemoved: false } runner && link.IsOnline(runner.Id)));

    /// <inheritdoc />
    public void DropSignIn(string? signIn)
    {
        // A restored copy of a suite shares its sign-ins with the suite it was made from.
        if (signIn is not null && !store.Suites.Any(suite => suite.Data.Engines.Any(engine => engine.SignInId == signIn)))
        {
            store.Defer(cancellation => worker.Send(new RunProviderAction { Action = ProviderAction.Forget, SignIn = signIn }, cancellation));
        }
    }

    private EngineData? Local(SuiteState suite, string? engineId)
        => engineId is not null && !suite.Data.IsLocalOff && suite.Data.LocalEngines.ContainsKey(engineId) ? store.Global.Engines.Find(engineId) : null;
}
