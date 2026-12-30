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

    /// <summary>Attached files.</summary>
    public IReadOnlyList<string> AttachmentIds { get; init; } = [];

    /// <summary>Whether to queue it.</summary>
    public bool Queue { get; init; } = false;
}
