namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Tracks a change, or stops.
/// </summary>
public sealed record SetTracking : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Whether to track.</summary>
    public required bool Tracked { get; init; }
}
