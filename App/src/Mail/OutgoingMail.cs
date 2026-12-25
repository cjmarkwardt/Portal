namespace Markwardt.Portal;

/// <summary>
/// A message to queue. Without a sender of its own it goes out as the one of the mail settings.
/// </summary>
internal sealed record OutgoingMail
{
    /// <summary>Gets the app that asked, or <see langword="null" /> for the portal's own mail.</summary>
    public string? AppId { get; init; }

    /// <summary>Gets the sender name.</summary>
    public string? SenderName { get; init; }

    /// <summary>Gets the sender address.</summary>
    public string? SenderAddress { get; init; }

    /// <summary>Gets the address it goes to.</summary>
    public required string To { get; init; }

    /// <summary>Gets the address replies go to.</summary>
    public string? ReplyTo { get; init; }

    /// <summary>Gets the subject.</summary>
    public required string Subject { get; init; }

    /// <summary>Gets the plain text body.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the HTML body.</summary>
    public string? Html { get; init; }
}
