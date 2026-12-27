namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a prepared or queued prompt.
/// </summary>
public sealed record RemovePrompt : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The prompt.</summary>
    public required string PromptId { get; init; }
}
