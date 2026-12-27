namespace Markwardt.Portal.Dev;

/// <summary>Ticks the scheduler while the module runs.</summary>
/// <param name="scheduler">The scheduler.</param>
/// <param name="logger">Reports failures.</param>
internal sealed class SchedulerService(IScheduler scheduler, ILogger<SchedulerService> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await scheduler.Tick(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "What was due could not be done.");
            }

            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await scheduler.Settle().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
