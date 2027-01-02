namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Sends or queues a prompt.
/// </summary>
public sealed record SendPrompt : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>A prepared prompt to send.</summary>
    public string? PromptId { get; init; }

    /// <summary>Or text to send.</summary>
    public string? Text { get; init; }

    /// <summary>
    /// The comments to quote, the report as <see cref="Quote.ReportId" />, or null to leave the prompt's quotes as
    /// they are. One already quoted keeps the words it was quoted with.
    /// </summary>
    public IReadOnlyList<string>? QuoteIds { get; init; }

    /// <summary>
    /// The answers of side chats to attach, or null to leave the prompt's as they are. One already attached stays as
    /// it was attached, whether or not its chat is still there.
    /// </summary>
    public IReadOnlyList<string>? AnswerIds { get; init; }

    /// <summary>Attached files.</summary>
    public IReadOnlyList<string> AttachmentIds { get; init; } = [];

    /// <summary>Whether to queue it.</summary>
    public bool Queue { get; init; } = false;

    /// <summary>
    /// Whether to switch the change to Act and have the AI fully implement the plan, with the text, which may be empty,
    /// added to that.
    /// </summary>
    public bool Act { get; init; } = false;
}
