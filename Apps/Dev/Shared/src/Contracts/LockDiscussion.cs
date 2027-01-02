namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Locks or unlocks a discussion.
/// </summary>
public sealed record LockDiscussion : IRequest<Done>
{
    /// <summary>The change whose discussion it is.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The mission whose discussion it is, where it is no change's.</summary>
    public string? CycleId { get; init; }

    /// <summary>Whether locked.</summary>
    public required bool Locked { get; init; }
}
