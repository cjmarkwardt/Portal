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

    /// <summary>Takes back what someone was told of a suite; only within <see cref="IStore.Run{T}" />.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="userId">Who.</param>
    void Withdraw(SuiteState suite, string userId);
}

/// <inheritdoc />
/// <param name="store">The state.</param>
/// <param name="push">The push messages.</param>
/// <param name="portal">The portal.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
/// <param name="voices">Puts current names in place of marks.</param>
internal sealed class Notifier(IStore store, IPushSender push, IPortal portal, TimeProvider time, ILogger<Notifier> logger, IVoices voices) : INotifier
{
    /// <inheritdoc />
    public string PushKey()
        => push.PublicKey(Key());

    /// <inheritdoc />
    public void Notify(IEnumerable<string> userIds, string title, string text, string url)
    {
        // Those banned from the suite it is of are told nothing of it, whoever asks to tell them.
        HashSet<string> banned = [.. store.Suites.Where(suite => suite.Data.Banned.Count > 0 && Leads(suite, url)).SelectMany(suite => suite.Data.Banned)];
        List<string> users = [.. userIds.Distinct().Where(userId => !banned.Contains(userId))];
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
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new { title = voices.Named(title), text = voices.Named(text), url }, DevJson.Options);
        store.Defer(deferred =>
        {
            // Push services can be slow, and nobody waits for them.
            _ = Task.Run(() => Deliver(targets, payload, key), CancellationToken.None);
            return Task.CompletedTask;
        });
    }

    /// <inheritdoc />
    public void Withdraw(SuiteState suite, string userId)
    {
        foreach (NotificationData item in store.Global.Notifications.Where(item => item.UserId == userId && Leads(suite, item.Url)).ToList())
        {
            store.Global.Notifications.Remove(item.Id);
        }
    }

    // Whether an address within the web app is of the suite or of something in it.
    private bool Leads(SuiteState suite, string url)
        => url.Split('?')[0].Split('/') is [string kind, string id] && kind switch
        {
            "suites" => id == suite.Id || id == suite.Data.UrlId,
            "products" => suite.Products.Find(id) is not null || suite.Imports.Find(id) is not null,
            "changes" => suite.Changes.Find(id) is not null,
            "releases" => suite.Releases.Find(id) is not null,
            "runs" => suite.Runs.Find(id) is not null,
            _ => false,
        };

    private async Task Deliver(IReadOnlyList<SubscriptionData> targets, ReadOnlyMemory<byte> payload, string key, CancellationToken cancellation = default)
    {
        try
        {
            string subject = (await portal.App(cancellation)).PortalUrl;
            foreach (SubscriptionData target in targets)
            {
                try
                {
                    // Push stops when the sign-in it was turned on in ends.
                    if (target.SessionId.Length > 0 && !await portal.Sessions.IsSignedIn(target.SessionId, cancellation))
                    {
                        await store.Run(() => store.Global.Subscriptions.Remove(target.Id), cancellation);
                        continue;
                    }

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
