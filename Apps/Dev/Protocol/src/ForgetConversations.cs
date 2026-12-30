namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Deletes the AI conversations of a change.
/// </summary>
public sealed record ForgetConversations : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
