namespace Markwardt.Portal.Dev;

/// <summary>What a viewer is shown of chats with the AI; only within <see cref="IStore.Run{T}" />.</summary>
internal interface IChatViews
{
    /// <summary>The questions and answers of a chat.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product it is about.</param>
    /// <param name="chat">The chat.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>The messages, oldest first.</returns>
    IReadOnlyList<SideChatMessage> Messages(SuiteState suite, ProductData product, ChatData chat, Caller caller);

    /// <summary>Whether a line's side chats hold an answer someone waits for and has not seen.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="lineId">The line, or null for none.</param>
    /// <param name="caller">Who asks.</param>
    /// <returns>Whether so.</returns>
    bool HasUnread(SuiteState suite, ProductData product, string? lineId, Caller caller);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
/// <param name="views">What is shown of quotes.</param>
/// <param name="voices">Names those the AI names by mark.</param>
internal sealed class ChatViews(IAccess access, IPeople people, IViews views, IVoices voices) : IChatViews
{
    /// <inheritdoc />
    public IReadOnlyList<SideChatMessage> Messages(SuiteState suite, ProductData product, ChatData chat, Caller caller)
        => [.. chat.Entries.Select(entry => new SideChatMessage
        {
            Id = entry.Id,
            IsAnswer = entry.IsAnswer,
            Author = people.Person(entry.AuthorId, suite.Data, product),
            Text = entry.IsAnswer ? voices.NamedInMarkdown(entry.Text) : entry.Text,
            Quotes = views.Quotes(suite, product, entry.Quotes, caller),
            Time = entry.Time,
            FilesTime = entry.FilesTime,
            AgentName = entry.AgentName,
        })];

    /// <inheritdoc />
    public bool HasUnread(SuiteState suite, ProductData product, string? lineId, Caller caller)
        => lineId is not null && caller.Id is { } userId
            && suite.Chats.Peek().Any(chat => chat.LineId == lineId && chat.CycleId is null && chat.IsUnreadBy(userId))
            && access.Has(suite.Data, userId, PermissionKeys.RunAi, product);
}
