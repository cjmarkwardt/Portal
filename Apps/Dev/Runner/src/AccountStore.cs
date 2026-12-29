namespace Markwardt.Portal.Dev.Runner;

/// <summary>What the runner keeps for an engine of an account, and never sends to Dev.</summary>
internal sealed record EngineSecret
{
    /// <summary>The sign-in it uses, which other engines of the account may share.</summary>
    public string? SignIn { get; init; }

    /// <summary>Its API key.</summary>
    public string? ApiKey { get; init; }
}

/// <summary>The engines of each registration: their keys and sign-ins.</summary>
internal interface IAccountStore
{
    /// <summary>What is kept for an engine.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="engineId">The engine.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>It, empty where nothing is kept.</returns>
    Task<EngineSecret> Find(string registrationId, string engineId, CancellationToken cancellation = default);

    /// <summary>Changes what is kept for an engine.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="engineId">The engine.</param>
    /// <param name="change">What to make of it.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once written.</returns>
    Task Change(string registrationId, string engineId, Func<EngineSecret, EngineSecret> change, CancellationToken cancellation = default);

    /// <summary>Forgets an engine.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="engineId">The engine.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>Once written.</returns>
    Task Remove(string registrationId, string engineId, CancellationToken cancellation = default);

    /// <summary>Forgets a registration.</summary>
    /// <param name="registrationId">The registration.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The sign-ins its engines used.</returns>
    Task<IReadOnlyList<string>> Delete(string registrationId, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where they are.</param>
internal sealed class AccountStore(RunnerPaths paths) : IAccountStore
{
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public async Task<EngineSecret> Find(string registrationId, string engineId, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            return (await Load(registrationId, cancellation)).GetValueOrDefault(engineId) ?? new();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task Change(string registrationId, string engineId, Func<EngineSecret, EngineSecret> change, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            Dictionary<string, EngineSecret> engines = await Load(registrationId, cancellation);
            EngineSecret? had = engines.GetValueOrDefault(engineId);
            EngineSecret changed = change(had ?? new());
            if (changed != had)
            {
                engines[engineId] = changed;
                await File(registrationId).Write(engines, cancellation);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task Remove(string registrationId, string engineId, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            Dictionary<string, EngineSecret> engines = await Load(registrationId, cancellation);
            if (engines.Remove(engineId))
            {
                await File(registrationId).Write(engines, cancellation);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> Delete(string registrationId, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            string[] signIns = [.. (await Load(registrationId, cancellation)).Values.Select(secret => secret.SignIn).OfType<string>().Distinct()];
            string folder = paths.Account(registrationId);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            return signIns;
        }
        finally
        {
            gate.Release();
        }
    }

    private SecretFile File(string registrationId)
        => new(Path.Combine(paths.Account(registrationId), "engines.json"));

    private async Task<Dictionary<string, EngineSecret>> Load(string registrationId, CancellationToken cancellation = default)
        => await File(registrationId).Read<Dictionary<string, EngineSecret>>(cancellation) ?? [];
}
