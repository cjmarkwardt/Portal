namespace Markwardt.Portal.Api;

/// <summary>
/// The conversations, contacts and blocked accounts of an account.
/// </summary>
public sealed record MessagesView
{
    /// <summary>Gets the conversations, the newest first.</summary>
    public IReadOnlyList<ConversationRow> Conversations { get; init; } = [];

    /// <summary>Gets the contacts.</summary>
    public IReadOnlyList<MessagePerson> Contacts { get; init; } = [];

    /// <summary>Gets the blocked accounts.</summary>
    public IReadOnlyList<MessagePerson> Blocked { get; init; } = [];
}
