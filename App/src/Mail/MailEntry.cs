namespace Markwardt.Portal;

/// <summary>
/// A message in the queue or recently sent.
/// </summary>
internal sealed record MailEntry
{
    /// <summary>Gets the number of the message.</summary>
    public required long Id { get; init; }

    /// <summary>Gets the message.</summary>
    public required OutgoingMail Mail { get; init; }

    /// <summary>Gets <c>queued</c>, <c>sent</c> or <c>failed</c>.</summary>
    public required string Status { get; init; }

    /// <summary>Gets how often sending was tried.</summary>
    public int Attempts { get; init; }

    /// <summary>Gets why the last try failed.</summary>
    public string? Error { get; init; }

    /// <summary>Gets when it was queued.</summary>
    public DateTimeOffset Created { get; init; }
}
