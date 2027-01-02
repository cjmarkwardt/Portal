namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Stands for isolation when it is turned off for development.
/// </summary>
internal sealed class NoIsolation : IIsolation
{
    /// <inheritdoc />
    public Task<IsolationSetup> Check(CancellationToken cancellation = default)
        => Task.FromResult(new IsolationSetup { IsSupported = true, IsReady = true, Checks = [new SetupCheck { Name = "Isolation", IsMet = true, Detail = "Turned off for development: work runs on this computer." }] });

    /// <inheritdoc />
    public Task<IsolationSetup> SetUp(CancellationToken cancellation = default)
        => Check(cancellation);

    /// <inheritdoc />
    public Task Remove(bool isKept, CancellationToken cancellation = default)
        => Task.CompletedTask;
}
