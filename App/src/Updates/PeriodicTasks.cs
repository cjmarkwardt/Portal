namespace Markwardt.Portal;

/// <summary>
/// What the portal does by itself: starting the apps when it starts, looking for releases every hour, and stopping the apps when it stops.
/// </summary>
internal sealed class PeriodicTasks(IAppManager apps, IModuleHost modules, IPortalUpdater updater, IJoinService joins, IHostApplicationLifetime lifetime, ILogger<PeriodicTasks> logger) : BackgroundService
{
    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await modules.StopAll(cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Listening comes first: that the portal is up does not depend on any app.
        TaskCompletionSource started = new();
        using CancellationTokenRegistration registration = lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await started.Task.WaitAsync(stoppingToken);

        await Try("record the start", () => updater.Started(stoppingToken));
        await Try("start the modules", () => apps.StartAll(stoppingToken));
        using PeriodicTimer timer = new(TimeSpan.FromHours(1));
        do
        {
            await Try("look for a portal release", () => updater.Check(stoppingToken));
            await Try("look for module releases", () => apps.CheckForUpdates(stoppingToken));
            await Try("delete unconfirmed accounts", () => joins.Cleanup(stoppingToken));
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
