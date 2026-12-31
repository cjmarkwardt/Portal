namespace Markwardt.Portal.Api;

/// <summary>
/// A reported message.
/// </summary>
public sealed record ReportRow
{
    /// <summary>Gets the identifier of the report.</summary>
    public required long Id { get; init; }

    /// <summary>Gets the account that sent it, while there is one.</summary>
    public string? SenderId { get; init; }

    /// <summary>Gets the name of the sender.</summary>
    public string Sender { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the sender is disabled.</summary>
    public bool SenderDisabled { get; init; }

    /// <summary>Gets the account that reported it, while there is one.</summary>
    public string? ReporterId { get; init; }

    /// <summary>Gets the name of who reported it.</summary>
    public string Reporter { get; init; } = string.Empty;

    /// <summary>Gets the text of the message.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Gets when the message was sent.</summary>
    public DateTimeOffset Sent { get; init; }

    /// <summary>Gets when it was reported.</summary>
    public DateTimeOffset Reported { get; init; }

    /// <summary>Gets the files the report keeps.</summary>
    public IReadOnlyList<MessageFileRow> Files { get; init; } = [];
}
