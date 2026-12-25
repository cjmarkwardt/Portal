namespace Markwardt.Portal;

/// <summary>
/// Hands a message to the SMTP server.
/// </summary>
internal interface IMailTransport
{
    /// <summary>Sends a message.</summary>
    Task Send(MailSettings settings, MimeMessage message, CancellationToken cancellation = default);
}

/// <inheritdoc />
internal sealed class MailTransport : IMailTransport
{
    /// <inheritdoc />
    public async Task Send(MailSettings settings, MimeMessage message, CancellationToken cancellation = default)
    {
        using SmtpClient client = new() { Timeout = 30000 };
        SecureSocketOptions security = settings.Security switch
        {
            "ssl" => SecureSocketOptions.SslOnConnect,
            "starttls" => SecureSocketOptions.StartTls,
            "none" => SecureSocketOptions.None,
            _ => SecureSocketOptions.Auto,
        };
        await client.ConnectAsync(settings.Host, settings.Port, security, cancellation);
        if (settings.User.Length > 0 && settings.Password.Length > 0)
        {
            await client.AuthenticateAsync(settings.User, settings.Password, cancellation);
        }

        await client.SendAsync(new SendRequest(message), cancellation);
        await client.DisconnectAsync(true, cancellation);
    }
}
