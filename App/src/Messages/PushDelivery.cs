namespace Markwardt.Portal;

/// <summary>
/// Sends push messages in the background, since push services can be slow and nobody waits for them.
/// </summary>
internal sealed class PushDelivery(IPushService push) : BackgroundService
{
    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
        => push.Run(stoppingToken);
}
