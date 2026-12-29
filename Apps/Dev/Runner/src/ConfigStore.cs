namespace Markwardt.Portal.Dev.Runner;

/// <summary>The setup on disk, which is for the computer's user alone.</summary>
internal interface IConfigStore
{
    /// <summary>Reads it.</summary>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The setup, or nothing where the runner is not installed.</returns>
    Task<RunnerConfig?> Read(CancellationToken cancellation = default);

    /// <summary>Writes a changed one.</summary>
    /// <param name="change">What to make of the one there is.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The setup written.</returns>
    Task<RunnerConfig> Change(Func<RunnerConfig?, RunnerConfig> change, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="paths">Where it is.</param>
internal sealed class ConfigStore(RunnerPaths paths) : IConfigStore
{
    private readonly SemaphoreSlim gate = new(1, 1);

    /// <inheritdoc />
    public async Task<RunnerConfig?> Read(CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            return await Load(cancellation);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<RunnerConfig> Change(Func<RunnerConfig?, RunnerConfig> change, CancellationToken cancellation = default)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            RunnerConfig changed = change(await Load(cancellation));
            await new SecretFile(paths.Config).Write(changed, cancellation);
            return changed;
        }
        finally
        {
            gate.Release();
        }
    }

    private Task<RunnerConfig?> Load(CancellationToken cancellation = default)
        => new SecretFile(paths.Config).Read<RunnerConfig>(cancellation);
}
