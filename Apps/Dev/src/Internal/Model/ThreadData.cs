namespace Markwardt.Portal.Dev;

/// <summary>An entry of the AI thread.</summary>
internal sealed record ThreadData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>What it is.</summary>
    public ThreadEntryKind Kind { get; set; }

    /// <summary>Who, empty for Dev.</summary>
    public string AuthorId { get; set; } = "";

    /// <summary>Gets or sets the prompt a prompt entry is of.</summary>
    public string? PromptId { get; set; }

    /// <summary>Gets or sets who wrote a prompt, when that is not who sent it.</summary>
    public string? WriterId { get; set; }

    /// <summary>Whether the planner of the cycle that made the change wrote a prompt, and no person.</summary>
    public bool IsOfCycle { get; set; }

    /// <summary>Gets or sets the role the writer of a prompt had when they wrote it.</summary>
    public Role AuthorRole { get; set; }

    /// <summary>Gets or sets the comments quoted in a prompt.</summary>
    public List<QuoteData> Quotes { get; set; } = [];

    /// <summary>Gets or sets the answers of side chats attached to a prompt.</summary>
    public List<AnswerData> Answers { get; set; } = [];

    /// <summary>The text.</summary>
    public string Text { get; set; } = "";

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>Files.</summary>
    public List<string> AttachmentIds { get; set; } = [];

    /// <summary>Gets or sets the agent that did it.</summary>
    public string? AgentName { get; set; }

    /// <summary>Gets or sets whose engine did it.</summary>
    public string? EngineOwnerId { get; set; }

    /// <summary>Gets or sets what a merge's AI altered itself.</summary>
    public List<ChangedFile> Alterations { get; set; } = [];

    /// <summary>Gets or sets who was handed the task that the text then is, for a status that is no word of the AI.</summary>
    public HelperEntryData? Helper { get; set; }
}
