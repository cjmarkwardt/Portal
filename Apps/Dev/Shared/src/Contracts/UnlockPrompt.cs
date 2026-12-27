namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Releases the edit lock.
/// </summary>
public sealed record UnlockPrompt : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The prompt.</summary>
    public required string PromptId { get; init; }
}
