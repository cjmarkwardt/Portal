namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or edits a prepared prompt.
/// </summary>
public sealed record SavePrompt : IRequest<IdResult>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The prompt, or null for a new one.</summary>
    public string? PromptId { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }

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
}
