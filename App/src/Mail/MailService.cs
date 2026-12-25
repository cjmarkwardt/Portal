namespace Markwardt.Portal;

/// <summary>
/// The sending of mail: a queue that is worked through, with retries.
/// </summary>
internal interface IMailService
{
    /// <summary>Reads the mail settings, or <see langword="null" /> when none were saved.</summary>
    Task<MailSettings?> Settings(CancellationToken cancellation = default);

    /// <summary>Saves the mail settings.</summary>
    Task SaveSettings(MailSettings settings, CancellationToken cancellation = default);

    /// <summary>Checks a message and queues it.</summary>
    Task Queue(OutgoingMail mail, CancellationToken cancellation = default);

    /// <summary>Sends a test message right away, so that a problem shows at once.</summary>
    Task Test(string to, CancellationToken cancellation = default);

    /// <summary>Lists the newest messages.</summary>
    Task<IReadOnlyList<MailEntry>> Recent(CancellationToken cancellation = default);

    /// <summary>Queues a failed message again.</summary>
    Task Retry(long id, CancellationToken cancellation = default);

    /// <summary>Tries every message whose time has come.</summary>
    Task Deliver(CancellationToken cancellation = default);

    /// <summary>Waits until something was queued or the time is over.</summary>
    Task Wait(TimeSpan most, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class MailService(IMailStore store, ISettingsStore settingsStore, IMailTransport transport, ILogger<MailService> logger) : IMailService
{
    private readonly SemaphoreSlim queued = new(0);

    private readonly string name = "mail";

    private readonly int attempts = 12;

    /// <inheritdoc />
    public async Task<MailSettings?> Settings(CancellationToken cancellation = default)
        => await settingsStore.Get(name, cancellation) is { } json ? JsonSerializer.Deserialize<MailSettings>(json) : null;

    /// <inheritdoc />
    public async Task SaveSettings(MailSettings settings, CancellationToken cancellation = default)
    {
        if (string.IsNullOrWhiteSpace(settings.Host) || settings.Port is < 1 or > 65535 || !EmailAddress.IsValid(settings.FromAddress))
        {
            throw new PortalException("Mail needs a server, a port and a sender address.");
        }

        await settingsStore.Set(name, JsonSerializer.Serialize(settings), cancellation);
    }

    /// <inheritdoc />
    public async Task Queue(OutgoingMail mail, CancellationToken cancellation = default)
    {
        if (mail.To is null || !EmailAddress.IsValid(mail.To))
        {
            throw new PortalException("The recipient is not an email address.");
        }

        if (mail.ReplyTo is not null && !EmailAddress.IsValid(mail.ReplyTo))
        {
            throw new PortalException("The reply-to is not an email address.");
        }

        if (string.IsNullOrWhiteSpace(mail.Subject) || mail.Subject.Any(char.IsControl) || (mail.Text is null && mail.Html is null))
        {
            throw new PortalException("A message needs a one-line subject and a body.");
        }

        await store.Add(mail, cancellation);
        queued.Release();
    }

    /// <inheritdoc />
    public async Task Test(string to, CancellationToken cancellation = default)
    {
        MailSettings settings = await Settings(cancellation) ?? throw new PortalException("Save the mail settings first.");
        if (!EmailAddress.IsValid(to))
        {
            throw new PortalException("That is not an email address.");
        }

        try
        {
            await transport.Send(settings, Compose(settings, new OutgoingMail { To = to, Subject = "Portal test message", Text = "Mail from the portal works." }), cancellation);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new PortalException($"The test message was not sent: {exception.Message}", exception);
        }
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<MailEntry>> Recent(CancellationToken cancellation = default)
        => store.Recent(100, cancellation);

    /// <inheritdoc />
    public async Task Retry(long id, CancellationToken cancellation = default)
    {
        await store.Retry(id, cancellation);
        queued.Release();
    }

    /// <inheritdoc />
    public async Task Deliver(CancellationToken cancellation = default)
    {
        await store.Prune(TimeSpan.FromDays(30), cancellation);
        MailSettings? settings = await Settings(cancellation);
        foreach (MailEntry entry in await store.Due(20, cancellation))
        {
            if (settings is null)
            {
                await store.Update(entry.Id, "queued", entry.Attempts, TimeSpan.FromMinutes(5), "Mail is not set up.", cancellation);
                continue;
            }

            int tried = entry.Attempts + 1;
            try
            {
                await transport.Send(settings, Compose(settings, entry.Mail), cancellation);
                await store.Update(entry.Id, "sent", tried, TimeSpan.Zero, null, cancellation);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A refusal of the message itself is final; anything about reaching or signing in to the server can be put right.
                bool refused = exception is SmtpCommandException { ErrorCode: SmtpErrorCode.RecipientNotAccepted or SmtpErrorCode.SenderNotAccepted or SmtpErrorCode.MessageNotAccepted } command
                    && (int)command.StatusCode >= 500;
                bool final = refused || tried >= attempts;
                logger.LogWarning("Mail {Id} was not sent (try {Attempt}): {Reason}", entry.Id, tried, exception.Message);
                await store.Update(entry.Id, final ? "failed" : "queued", tried, Backoff(tried), exception.Message, cancellation);
            }
        }
    }

    /// <inheritdoc />
    public async Task Wait(TimeSpan most, CancellationToken cancellation = default)
    {
        await queued.WaitAsync(most, cancellation);
        while (await queued.WaitAsync(0, cancellation))
        {
        }
    }

    private TimeSpan Backoff(int tried)
        => TimeSpan.FromSeconds(Math.Min(TimeSpan.FromHours(6).TotalSeconds, 30 * Math.Pow(2, tried - 1)));

    private MimeMessage Compose(MailSettings settings, OutgoingMail mail)
    {
        MimeMessage message = new();
        message.From.Add(new MailboxAddress(mail.SenderName ?? settings.FromName, mail.SenderAddress ?? settings.FromAddress));
        message.To.Add(MailboxAddress.Parse(mail.To));
        if (mail.ReplyTo is not null)
        {
            message.ReplyTo.Add(MailboxAddress.Parse(mail.ReplyTo));
        }

        message.Subject = mail.Subject;
        message.Body = new BodyBuilder { TextBody = mail.Text, HtmlBody = mail.Html }.ToMessageBody();
        return message;
    }
}
