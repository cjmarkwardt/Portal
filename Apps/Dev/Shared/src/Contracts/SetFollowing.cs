namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Follows a change, which gives notices of it, or stops.
/// </summary>
public sealed record SetFollowing : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether to follow.</summary>
    public required bool Followed { get; init; }
}
