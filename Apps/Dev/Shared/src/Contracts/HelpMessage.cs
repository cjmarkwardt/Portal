namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A question or an answer of a help chat.
/// </summary>
public sealed record HelpMessage
{
    /// <summary>Whether the AI wrote it.</summary>
    public bool IsAnswer { get; init; }

    /// <summary>The text, in markdown for an answer.</summary>
    public required string Text { get; init; }

    /// <summary>When.</summary>
    public DateTimeOffset Time { get; init; }
}
