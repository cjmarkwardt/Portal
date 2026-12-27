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

    /// <summary>Attached files.</summary>
    public IReadOnlyList<string> AttachmentIds { get; init; } = [];
}
