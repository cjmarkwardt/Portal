namespace Markwardt.Portal.Dev.Runner;

/// <summary>
/// Leaves the process's signals alone. A host's usual lifetime takes over the signal to stop, and would stop only the
/// server inside the runner, not the runner.
/// </summary>
internal sealed class EmbeddedLifetime : IHostLifetime
{
    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task WaitForStartAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
