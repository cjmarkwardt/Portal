namespace Markwardt.Portal;

/// <summary>
/// What the portal does by itself: starting the apps when it starts, and looking for releases every hour.
/// </summary>
internal sealed class PeriodicTasks(IAppManager apps, IPortalUpdater updater, IHostApplicationLifetime lifetime, ILogger<PeriodicTasks> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Apps reach the portal as they start, so it has to be listening first.
        TaskCompletionSource started = new();
        using CancellationTokenRegistration registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(stoppingToken);

        await Try("record the start", () => updater.Started(stoppingToken));
        await Try("start the apps", () => apps.Reconcile(stoppingToken));
        using PeriodicTimer timer = new(TimeSpan.FromHours(1));
        do
        {
            await Try("trim the logs", () => apps.TrimLogs(stoppingToken));
            await Try("look for a portal release", () => updater.Check(stoppingToken));
            await Try("look for app releases", () => apps.CheckForUpdates(stoppingToken));
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task Try(string task, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Could not {Task}: {Reason}", task, exception.Message);
        }
    }
}
