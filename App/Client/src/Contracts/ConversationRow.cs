namespace Markwardt.Portal.Api;

/// <summary>
/// A conversation in the list of them.
/// </summary>
public sealed record ConversationRow
{
    /// <summary>Gets whom it is with.</summary>
    public required MessagePerson Person { get; init; }

    /// <summary>Gets the start of the newest message.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Gets when the newest message was sent.</summary>
    public DateTimeOffset Time { get; init; }

    /// <summary>Gets how many messages are unread.</summary>
    public int Unread { get; init; }
}
