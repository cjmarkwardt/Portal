namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Marks a change as seen.
/// </summary>
public sealed record MarkSeen : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
