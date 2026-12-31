namespace Markwardt.Portal;

/// <summary>
/// Tells browsers of new notices and messages. A browser is told for as long as the login that turned it on stands,
/// and once of each thing, at whichever of its addresses it was turned on.
/// </summary>
internal interface IPushService
{
    /// <summary>Gets the key browsers subscribe with.</summary>
    Task<string> PublicKey(CancellationToken cancellation = default);

    /// <summary>Tells whether a browser is told things for the signed-in account.</summary>
    Task<bool> IsOn(string sessionId, string endpoint, CancellationToken cancellation = default);

    /// <summary>Turns push on for a browser, until its sign-in ends.</summary>
    /// <exception cref="PortalException">It is not a browser's subscription.</exception>
    Task Subscribe(string userId, string sessionId, string host, PushRequest request, CancellationToken cancellation = default);

    /// <summary>Turns push off for a browser.</summary>
    Task Unsubscribe(string userId, string endpoint, CancellationToken cancellation = default);

    /// <summary>Has an account's browsers told something, without waiting for it.</summary>
    void Queue(PushMessage message);

    /// <summary>Tells the browsers of what was noted, until cancelled.</summary>
    Task Run(CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class PushService(IDatabase database, ISettingsStore settings, IPushSender sender, PortalConfig config, TimeProvider time, ILogger<PushService> logger) : IPushService
{
    private readonly string setting = "push.key";

    private readonly int most = 20;

    private readonly SemaphoreSlim making = new(1, 1);

    private readonly Channel<PushMessage> noted =
        Channel.CreateBounded<PushMessage>(new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest });

    /// <inheritdoc />
    public async Task<string> PublicKey(CancellationToken cancellation = default)
        => sender.PublicKey(await Key(cancellation));

    /// <inheritdoc />
    public async Task<bool> IsOn(string sessionId, string endpoint, CancellationToken cancellation = default)
        => await database.Scalar<long>("SELECT COUNT(*) FROM push_subscriptions WHERE id = $id AND session_id = $session", [("$id", Secrets.Hash(endpoint)), ("$session", sessionId)], cancellation) > 0;

    /// <inheritdoc />
    public async Task Subscribe(string userId, string sessionId, string host, PushRequest request, CancellationToken cancellation = default)
    {
        if (request.Endpoint.Length > 1000
            || !Uri.TryCreate(request.Endpoint, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps || address.Port != 443
            || !IsKey(request.P256dh, 65) || !IsKey(request.Auth, 16))
        {
            throw new PortalException("That is not a push subscription.");
        }

        await database.Execute(
            "INSERT OR REPLACE INTO push_subscriptions(id, user_id, session_id, endpoint, p256dh, auth, host, created) VALUES($id, $user, $session, $endpoint, $key, $auth, $host, $now)",
            [
                ("$id", Secrets.Hash(request.Endpoint)), ("$user", userId), ("$session", sessionId), ("$endpoint", request.Endpoint),
                ("$key", request.P256dh), ("$auth", request.Auth), ("$host", host), ("$now", time.GetUtcNow().ToUnixTimeSeconds()),
            ],
            cancellation);
        await database.Execute(
            "DELETE FROM push_subscriptions WHERE user_id = $user AND id NOT IN (SELECT id FROM push_subscriptions WHERE user_id = $user ORDER BY created DESC, rowid DESC LIMIT $most)",
            [("$user", userId), ("$most", most)],
            cancellation);
    }

    /// <inheritdoc />
    public async Task Unsubscribe(string userId, string endpoint, CancellationToken cancellation = default)
        => await database.Execute("DELETE FROM push_subscriptions WHERE id = $id AND user_id = $user", [("$id", Secrets.Hash(endpoint)), ("$user", userId)], cancellation);

    /// <inheritdoc />
    public void Queue(PushMessage message)
        => noted.Writer.TryWrite(message);

    /// <inheritdoc />
    public async Task Run(CancellationToken cancellation = default)
    {
        await foreach (PushMessage message in noted.Reader.ReadAllAsync(cancellation))
        {
            try
            {
                await Deliver(message, cancellation);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning("Push messages were not sent: {Reason}", exception.Message);
            }
        }
    }

    private async Task Deliver(PushMessage message, CancellationToken cancellation)
    {
        IReadOnlyList<PushSubscription> targets = await database.Query(
            """
            SELECT p.id, p.endpoint, p.p256dh, p.auth, p.session_id, p.host FROM push_subscriptions p
            JOIN users u ON u.id = p.user_id JOIN sessions s ON s.id = p.session_id
            WHERE p.user_id = $user AND u.disabled = 0 ORDER BY p.created DESC, p.rowid DESC
            """,
            row => new PushSubscription { Id = row.GetString(0), Endpoint = row.GetString(1), P256dh = row.GetString(2), Auth = row.GetString(3), Session = row.GetString(4), Host = row.GetString(5) },
            [("$user", message.UserId)],
            cancellation);
        if (targets.Count == 0)
        {
            return;
        }

        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new { title = message.Title, body = message.Body, url = message.Url, tag = message.Tag, id = message.Notice });
        string key = await Key(cancellation);
        string host = new Uri(message.Url).Host;

        // A browser that has it on at several addresses is told once, preferably at the one it leads to.
        foreach (IGrouping<string, PushSubscription> browser in targets.GroupBy(target => target.Session))
        {
            foreach (PushSubscription target in browser.OrderBy(target => string.Equals(target.Host, host, StringComparison.OrdinalIgnoreCase) ? 0 : 1))
            {
                if (!await Send(target, payload, key, cancellation))
                {
                    break;
                }
            }
        }
    }

    // Whether the browser's subscription is gone, so that another of its own is to be tried.
    private async Task<bool> Send(PushSubscription target, ReadOnlyMemory<byte> payload, string key, CancellationToken cancellation)
    {
        try
        {
            if (await sender.Send(target, payload, key, config.PortalUrl, cancellation))
            {
                await database.Execute("DELETE FROM push_subscriptions WHERE id = $id", [("$id", target.Id)], cancellation);
                return true;
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or CryptographicException or UriFormatException or FormatException or SocketException
            || (exception is OperationCanceledException && !cancellation.IsCancellationRequested))
        {
            logger.LogDebug(exception, "A push message was not delivered.");
        }

        return false;
    }

    private bool IsKey(string text, int length)
    {
        Span<byte> bytes = stackalloc byte[128];
        return text.Length <= 128 && Base64Url.IsValid(text) && Base64Url.TryDecodeFromChars(text, bytes, out int written) && written == length;
    }

    private async Task<string> Key(CancellationToken cancellation)
    {
        await making.WaitAsync(cancellation);
        try
        {
            if (await settings.Get(setting, cancellation) is not { } key)
            {
                key = sender.CreateKey();
                await settings.Set(setting, key, cancellation);
            }

            return key;
        }
        finally
        {
            making.Release();
        }
    }
}
