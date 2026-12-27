namespace Markwardt.Portal.Dev;

/// <summary>Tells people what happened, in the app and by browser push.</summary>
internal interface INotifier
{
    /// <summary>The key browsers subscribe with; only within <see cref="IStore.Run{T}" />.</summary>
    /// <returns>The public key.</returns>
    string PushKey();

    /// <summary>Notifies users; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="userIds">Who.</param>
    /// <param name="title">The title.</param>
    /// <param name="text">The text.</param>
    /// <param name="url">Where it leads, within the web app.</param>
    void Notify(IEnumerable<string> userIds, string title, string text, string url);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="push">The push messages.</param>
/// <param name="portal">The portal.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
internal sealed class Notifier(IStore store, IPushSender push, IPortal portal, TimeProvider time, ILogger<Notifier> logger) : INotifier
{
    /// <inheritdoc />
    public string PushKey()
        => push.PublicKey(Key());

    /// <inheritdoc />
    public void Notify(IEnumerable<string> userIds, string title, string text, string url)
    {
        List<string> users = [.. userIds.Distinct()];
        if (users.Count == 0)
        {
            return;
        }

        foreach (string userId in users)
        {
            store.Global.Notifications.Add(new() { Id = Ids.New(), UserId = userId, Title = title, Text = text, Url = url, Time = time.GetUtcNow() });
            foreach (NotificationData old in store.Global.Notifications.Where(item => item.UserId == userId).OrderByDescending(item => item.Time).Skip(100).ToList())
            {
                store.Global.Notifications.Remove(old.Id);
            }
        }

        List<SubscriptionData> targets = [.. store.Global.Subscriptions.Where(item => users.Contains(item.UserId))];
        if (targets.Count == 0)
        {
            return;
        }

        string key = Key();
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new { title, text, url }, DevJson.Options);
        store.Defer(deferred =>
        {
            // Push services can be slow, and nobody waits for them.
            _ = Task.Run(() => Deliver(targets, payload, key), CancellationToken.None);
            return Task.CompletedTask;
        });
    }

    private async Task Deliver(IReadOnlyList<SubscriptionData> targets, ReadOnlyMemory<byte> payload, string key, CancellationToken cancellation = default)
    {
        try
        {
            string subject = (await portal.App(cancellation)).PortalUrl;
            foreach (SubscriptionData target in targets)
            {
                try
                {
                    if (await push.Send(target, payload, key, subject, cancellation))
                    {
                        await store.Run(() => store.Global.Subscriptions.Remove(target.Id), cancellation);
                    }
                }
                catch (Exception exception) when (exception is HttpRequestException or CryptographicException or UriFormatException or FormatException or OperationCanceledException)
                {
                    logger.LogDebug(exception, "A push message was not delivered.");
                }
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Push messages were not sent.");
        }
    }

    private string Key()
    {
        if (store.Global.Meta.VapidKey.Length == 0)
        {
            store.Global.Meta.VapidKey = push.CreateKey();
        }

        return store.Global.Meta.VapidKey;
    }
}
