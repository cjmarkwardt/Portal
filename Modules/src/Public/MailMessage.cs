namespace Markwardt.Portal.Modules;

/// <summary>
/// A message an app asks the portal to send.
/// </summary>
public sealed record MailMessage
{
    /// <summary>Gets the address it goes to.</summary>
    public required string To { get; init; }

    /// <summary>Gets the subject.</summary>
    public required string Subject { get; init; }

    /// <summary>Gets the plain text body.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the HTML body.</summary>
    public string? Html { get; init; }

    /// <summary>Gets the address replies go to; the portal receives none itself.</summary>
    public string? ReplyTo { get; init; }
}
