namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A question or an answer of a side chat.
/// </summary>
public sealed record SideChatMessage
{
    /// <summary>The identifier, by which an answer is attached to a prompt.</summary>
    public required string Id { get; init; }

    /// <summary>Whether the AI wrote it.</summary>
    public bool IsAnswer { get; init; }

    /// <summary>Who asked, Dev for an answer.</summary>
    public required Person Author { get; init; }

    /// <summary>The text, in markdown.</summary>
    public required string Text { get; init; }

    /// <summary>The comments of a mission's discussion quoted in it.</summary>
    public IReadOnlyList<Quote> Quotes { get; init; } = [];

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; init; }

    /// <summary>For an answer, when the files it was made from were as they were.</summary>
    public DateTimeOffset? FilesTime { get; init; }

    /// <summary>For an answer, the agent that gave it.</summary>
    public string? AgentName { get; init; }
}
