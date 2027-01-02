namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Deletes a comment.
/// </summary>
public sealed record DeleteComment : IRequest<Done>
{
    /// <summary>The change whose discussion it is.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The mission whose discussion it is, where it is no change's.</summary>
    public string? CycleId { get; init; }

    /// <summary>The comment.</summary>
    public required string CommentId { get; init; }
}
