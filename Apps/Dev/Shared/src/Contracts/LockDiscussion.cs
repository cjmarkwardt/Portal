namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Locks or unlocks a discussion.
/// </summary>
public sealed record LockDiscussion : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether locked.</summary>
    public required bool Locked { get; init; }
}
