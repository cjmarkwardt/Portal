namespace Markwardt.Portal.Dev;

/// <summary>A prepared or queued prompt.</summary>
internal sealed record PromptData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The text.</summary>
    public string Text { get; set; } = "";

    /// <summary>Who wrote it last.</summary>
    public string AuthorId { get; set; } = "";

    /// <summary>Whether the planner of the cycle that made the change wrote it, and no person.</summary>
    public bool IsOfCycle { get; set; }

    /// <summary>Gets or sets the role the author had when they wrote it.</summary>
    public Role AuthorRole { get; set; }

    /// <summary>Gets or sets the comments quoted in it, apart from its own text.</summary>
    public List<QuoteData> Quotes { get; set; } = [];

    /// <summary>Gets or sets the answers of side chats attached to it.</summary>
    public List<AnswerData> Answers { get; set; } = [];

    /// <summary>Files.</summary>
    public List<string> AttachmentIds { get; set; } = [];

    /// <summary>Gets the files that go with it, those of what it quotes included.</summary>
    [JsonIgnore]
    public IEnumerable<string> Files => AttachmentIds.Concat(Quotes.SelectMany(quote => quote.AttachmentIds)).Distinct();

    /// <summary>Who saved it, or empty for one saved before that was kept, which its writer stands for.</summary>
    public string OwnerId { get; set; } = "";

    /// <summary>Whether it is a saved prompt that its owner alone is shown, until they share it.</summary>
    public bool IsPrivate { get; set; }

    /// <summary>Gets whose it is to share or to keep.</summary>
    [JsonIgnore]
    public string Owner => OwnerId.Length > 0 ? OwnerId : AuthorId;

    /// <summary>The first prepared prompt.</summary>
    public bool IsFirst { get; set; }

    /// <summary>Who edits it.</summary>
    public string? LockedById { get; set; }

    /// <summary>When the lock lapses.</summary>
    public DateTimeOffset LockedUntil { get; set; }

    /// <summary>Who queued it, empty for the cycle that made the change.</summary>
    public string? UserId { get; set; }

    /// <summary>Whether it was sent to work that no longer took it.</summary>
    public bool IsReturned { get; set; }

    /// <summary>Whether it is of work paused before the AI had it, which dropping the work abandons.</summary>
    public bool IsOfPausedWork { get; set; }

    /// <summary>Whether someone is shown it: everyone who sees prompts, or for a private one its owner alone.</summary>
    /// <param name="userId">Who looks, or null for a visitor.</param>
    /// <returns>Whether so.</returns>
    public bool IsSeenBy(string? userId)
        => !IsPrivate || Owner == userId;
}
