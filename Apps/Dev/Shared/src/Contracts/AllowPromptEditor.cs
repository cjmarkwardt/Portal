namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Lets the reporter or a commenter edit prompts of a change.
/// </summary>
public sealed record AllowPromptEditor : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The user.</summary>
    public required string UserId { get; init; }

    /// <summary>One prompt, or null for all.</summary>
    public string? PromptId { get; init; }

    /// <summary>Whether allowed.</summary>
    public bool Allowed { get; init; } = true;
}
