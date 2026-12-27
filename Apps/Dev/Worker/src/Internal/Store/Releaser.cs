namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Releases a semaphore when disposed.
/// </summary>
/// <param name="gate">The semaphore.</param>
internal sealed class Releaser(SemaphoreSlim gate) : IDisposable
{
    /// <inheritdoc />
    public void Dispose()
        => gate.Release();
}
