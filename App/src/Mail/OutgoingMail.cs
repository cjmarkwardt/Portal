namespace Markwardt.Portal;

/// <summary>
/// A message to queue.
/// </summary>
internal sealed record OutgoingMail
{
    /// <summary>Gets the address it goes to.</summary>
    public required string To { get; init; }

    /// <summary>Gets the account it is about, with which it is deleted.</summary>
    public string? UserId { get; init; }

    /// <summary>Gets the address replies go to.</summary>
    public string? ReplyTo { get; init; }

    /// <summary>Gets the subject.</summary>
    public required string Subject { get; init; }

    /// <summary>Gets the plain text body.</summary>
    public string? Text { get; init; }

    /// <summary>Gets the HTML body.</summary>
    public string? Html { get; init; }
}
