namespace Markwardt.Portal.Api;

/// <summary>
/// The messages with one account, and what may be done there.
/// </summary>
public sealed record ConversationView
{
    /// <summary>Gets whom it is with.</summary>
    public required MessagePerson Person { get; init; }

    /// <summary>Gets the messages, the oldest first.</summary>
    public IReadOnlyList<MessageRow> Messages { get; init; } = [];

    /// <summary>Gets a value indicating whether there are earlier ones.</summary>
    public bool Earlier { get; init; }

    /// <summary>Gets a value indicating whether the viewer blocked the account.</summary>
    public bool IsBlocked { get; init; }

    /// <summary>Gets a value indicating whether a message can be sent.</summary>
    public bool CanSend { get; init; }

    /// <summary>Gets a value indicating whether files can be sent too.</summary>
    public bool CanAttach { get; init; }

    /// <summary>Gets the largest a file may be in bytes, where zero is any size.</summary>
    public long FileLimit { get; init; }
}
