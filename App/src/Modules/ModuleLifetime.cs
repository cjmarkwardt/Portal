namespace Markwardt.Portal;

/// <summary>
/// A module starts and stops when the portal says so, not on the signals of the process.
/// </summary>
internal sealed class ModuleLifetime : IHostLifetime
{
    /// <inheritdoc />
    public Task WaitForStartAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
