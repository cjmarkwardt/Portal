namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// Takes up the jobs of before when the worker starts, and keeps them when it stops.
/// </summary>
/// <param name="options">How the worker was started.</param>
/// <param name="queue">The jobs.</param>
/// <param name="lifetime">Says when the server listens.</param>
internal sealed class WorkerLifetime(WorkerOptions options, IJobQueue queue, IHostApplicationLifetime lifetime) : IHostedService
{
    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        lifetime.ApplicationStarted.Register(() =>
        {
            // Only this user may give the worker work.
            if (OperatingSystem.IsLinux() && File.Exists(options.Socket))
            {
                File.SetUnixFileMode(options.Socket, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        });

        if (options.IsFresh)
        {
            queue.Discard();
        }

        await queue.Resume(cancellationToken);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
        => queue.Shutdown();
}
