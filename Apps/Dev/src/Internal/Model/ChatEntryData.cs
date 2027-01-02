namespace Markwardt.Portal.Dev;

/// <summary>A question or an answer of a side chat.</summary>
internal sealed record ChatEntryData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>Whether the AI wrote it.</summary>
    public bool IsAnswer { get; set; }

    /// <summary>Who asked.</summary>
    public string AuthorId { get; set; } = "";

    /// <summary>The role they had when they asked.</summary>
    public Role AuthorRole { get; set; }

    /// <summary>The text.</summary>
    public string Text { get; set; } = "";

    /// <summary>The comments of a mission's discussion quoted to its planner.</summary>
    public List<QuoteData> Quotes { get; set; } = [];

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; set; }

    /// <summary>For an answer, when the files it was made from were as they were.</summary>
    public DateTimeOffset? FilesTime { get; set; }

    /// <summary>For an answer, the agent that gave it.</summary>
    public string? AgentName { get; set; }
}
