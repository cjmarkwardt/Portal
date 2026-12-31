namespace Markwardt.Portal;

/// <summary>
/// What the portal does by itself: starting the modules when it starts, looking for releases every hour, and stopping the modules when it stops.
/// </summary>
internal sealed class PeriodicTasks(IAppManager apps, IModuleHost modules, IPortalUpdater updater, IJoinService joins, IAccountUpgrade upgrade, IMessageCleanup cleanup, ISpaceMover mover, IPortalBackups backups, IHostApplicationLifetime lifetime, ILogger<PeriodicTasks> logger) : BackgroundService
{
    /// <inheritdoc />
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        // A move under way ends itself and is cleared up at the next start.
        await mover.Wait().WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        // Stopped by someone while an update is starting, the same version is tried again rather than undone.
        if (updater.IsUnconfirmed && !apps.IsUndoing)
        {
            updater.Interrupted();
        }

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

        // Before the modules look at their data.
        await Try("clear up an interrupted move", () => mover.Recover(stoppingToken));
        await Try("start the modules", () => apps.StartAll(stoppingToken));

        // With an update still to be confirmed, the previous version may yet run on the same database.
        if (!updater.IsUnconfirmed)
        {
            await Try("finish upgrading accounts", () => upgrade.Settle(stoppingToken));
        }

        using PeriodicTimer timer = new(TimeSpan.FromHours(1));
        do
        {
            await Try("look for a portal release", () => updater.Check(stoppingToken));
            await Try("delete unconfirmed accounts", () => joins.Cleanup(stoppingToken));
            await Try("remove expired messages and files", () => cleanup.Run(stoppingToken));
            await Try("finish deleting accounts", () => modules.CatchUp(stoppingToken));
            await Try("clear up what moves left", () => mover.IsMoving ? Task.CompletedTask : mover.Recover(stoppingToken));
            await Try("back up the portal", () => backups.MakeDue(stoppingToken));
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
