namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Ends a loop.
/// </summary>
public sealed record CancelLoop : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
