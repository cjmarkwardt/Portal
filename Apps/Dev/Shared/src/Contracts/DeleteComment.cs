namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Deletes a comment.
/// </summary>
public sealed record DeleteComment : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The comment.</summary>
    public required string CommentId { get; init; }
}
