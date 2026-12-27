namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Edits a comment.
/// </summary>
public sealed record EditComment : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The comment.</summary>
    public required string CommentId { get; init; }

    /// <summary>The text.</summary>
    public required string Text { get; init; }
}
