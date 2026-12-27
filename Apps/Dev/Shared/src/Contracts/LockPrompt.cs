namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Takes the edit lock of a prompt, or keeps it; refused when another has it.
/// </summary>
public sealed record LockPrompt : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The prompt.</summary>
    public required string PromptId { get; init; }

    /// <summary>Whether to take it from another, for moderators.</summary>
    public bool TakeOver { get; init; } = false;
}
