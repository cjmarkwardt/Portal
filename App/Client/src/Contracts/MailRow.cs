namespace Markwardt.Portal.Api;

/// <summary>
/// A message.
/// </summary>
public sealed record MailRow
{
    /// <summary>Gets the number.</summary>
    public long Id { get; init; }

    /// <summary>Gets when it was queued.</summary>
    public required DateTimeOffset Created { get; init; }

    /// <summary>Gets who sent it.</summary>
    public required string From { get; init; }

    /// <summary>Gets the recipient.</summary>
    public required string To { get; init; }

    /// <summary>Gets the subject.</summary>
    public required string Subject { get; init; }

    /// <summary>Gets queued, sent or failed.</summary>
    public required string Status { get; init; }

    /// <summary>Gets why it failed.</summary>
    public string? Error { get; init; }
}
