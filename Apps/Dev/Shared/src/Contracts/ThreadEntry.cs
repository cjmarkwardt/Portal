namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// An entry of a change's AI thread.
/// </summary>
public sealed record ThreadEntry
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>What it is.</summary>
    public required ThreadEntryKind Kind { get; init; }

    /// <summary>Who sent it, Dev for the AI's own.</summary>
    public required Person Author { get; init; }

    /// <summary>The text, in markdown.</summary>
    public required string Text { get; init; }

    /// <summary>When.</summary>
    public required DateTimeOffset Time { get; init; }

    /// <summary>The comments quoted in a prompt.</summary>
    public IReadOnlyList<Quote> Quotes { get; init; } = [];

    /// <summary>The answers of side chats attached to a prompt.</summary>
    public IReadOnlyList<AttachedAnswer> Answers { get; init; } = [];

    /// <summary>Attached files.</summary>
    public IReadOnlyList<Attachment> Attachments { get; init; } = [];

    /// <summary>The agent that did it.</summary>
    public string? AgentName { get; init; }

    /// <summary>Whose engine did it.</summary>
    public Person? EngineOwner { get; init; }

    /// <summary>What a merge's AI altered itself, for those who see the files.</summary>
    public IReadOnlyList<ChangedFile> Alterations { get; init; } = [];

    /// <summary>For a status that is a task handed to a helper, which the text then is: to whom, and how that went.</summary>
    public HelperEntry? Helper { get; init; }
}
