namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A side chat in the list of a change.
/// </summary>
public sealed record SideChatSummary
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>How its first question begins.</summary>
    public required string Title { get; init; }

    /// <summary>Who started it.</summary>
    public required Person Owner { get; init; }

    /// <summary>Whether others see it.</summary>
    public bool IsShared { get; init; }

    /// <summary>Whether a question is being answered.</summary>
    public bool IsAnswering { get; init; }

    /// <summary>What that question is at, or null when none is being answered.</summary>
    public string? Activity { get; init; }

    /// <summary>Whether it holds an answer the viewer waits for and has not seen.</summary>
    public bool IsUnread { get; init; }

    /// <summary>When something was last said in it.</summary>
    public DateTimeOffset Updated { get; init; }
}
