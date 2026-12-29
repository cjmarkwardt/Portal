namespace Markwardt.Portal.Dev;

/// <summary>
/// Local engines leaving suites and going for good; only within <see cref="IStore.Run{T}" />.
/// </summary>
internal interface ILocalEngines
{
    /// <summary>Takes an engine out of a suite, cutting off what it works on there.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="engineId">The engine.</param>
    void Leave(SuiteState suite, string engineId);

    /// <summary>Removes an engine from every suite and has its runner forget it.</summary>
    /// <param name="engine">The engine.</param>
    void Delete(EngineData engine);

    /// <summary>Takes out of a suite the engines of those who are no longer a developer anywhere in it.</summary>
    /// <param name="suite">The suite.</param>
    void Prune(SuiteState suite);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="machine">The change states.</param>
/// <param name="link">Tells the runners.</param>
internal sealed class LocalEngines(IStore store, IAccess access, IPeople people, IChangeMachine machine, IRunnerLink link) : ILocalEngines
{
    /// <inheritdoc />
    public void Leave(SuiteState suite, string engineId)
    {
        if (suite.Data.LocalEngines.ContainsKey(engineId))
        {
            // While it is still there to be named in what is noted.
            machine.Withdraw(suite, engineId);
            suite.Data.LocalEngines.Remove(engineId);
        }
    }

    /// <inheritdoc />
    public void Delete(EngineData engine)
    {
        foreach (SuiteState suite in store.Suites.ToList())
        {
            Leave(suite, engine.Id);
        }

        store.Global.Engines.Remove(engine.Id);

        // A sign-in another engine of the runner shares stays on it.
        string? signIn = store.Global.Engines.Any(other => other.ComputerId == engine.ComputerId && other.SignInId == engine.SignInId) ? null : engine.SignInId;
        link.Queue(new()
        {
            Id = Ids.New(),
            ComputerId = engine.ComputerId!,
            Job = new() { Id = Ids.New(), Kind = RunnerJobKind.Forget, SuiteId = "", ProductId = "", ProductFolder = "", CopyKey = "", EngineId = engine.Id, SignInId = signIn },
        });
    }

    /// <inheritdoc />
    public void Prune(SuiteState suite)
    {
        foreach (string engineId in suite.Data.LocalEngines.Keys.ToList())
        {
            if (store.Global.Engines.Find(engineId) is not { } engine || people.Find(engine.OwnerId!) is null
                || !access.Actual(() => access.HasAnywhere(suite, engine.OwnerId, PermissionKeys.AddEngines)))
            {
                Leave(suite, engineId);
            }
        }
    }
}
