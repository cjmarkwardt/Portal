namespace Markwardt.Portal;

/// <summary>
/// Works through the mail queue for as long as the portal runs.
/// </summary>
internal sealed class MailDelivery(IMailService mail, ILogger<MailDelivery> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await mail.Deliver(stoppingToken);
                await mail.Wait(TimeSpan.FromSeconds(10), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The mail queue could not be worked through.");
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
    }
}
