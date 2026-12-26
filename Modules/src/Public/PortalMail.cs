namespace Markwardt.Portal.Modules;

/// <summary>
/// Sends mail through the portal, which queues it and retries until it is delivered to the mail provider.
/// </summary>
public interface IPortalMail
{
    /// <summary>
    /// Queues a message.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="cancellation">Cancels the request.</param>
    /// <returns>A task that completes once the portal has the message.</returns>
    /// <exception cref="ArgumentException">The portal refused the message.</exception>
    Task Send(MailMessage message, CancellationToken cancellation = default);
}

/// <summary>
/// Shorthands for sending mail.
/// </summary>
public static class PortalMailExtensions
{
    extension(IPortalMail mail)
    {
        /// <summary>
        /// Queues a plain text message.
        /// </summary>
        /// <param name="to">The address it goes to.</param>
        /// <param name="subject">The subject.</param>
        /// <param name="text">The body.</param>
        /// <param name="cancellation">Cancels the request.</param>
        /// <returns>A task that completes once the portal has the message.</returns>
        public Task Send(string to, string subject, string text, CancellationToken cancellation = default)
            => mail.Send(new MailMessage { To = to, Subject = subject, Text = text }, cancellation);
    }
}
