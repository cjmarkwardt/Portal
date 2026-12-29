namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Cancels a move of a change to another engine, leaving it on the engine it had.
/// </summary>
public sealed record CancelMove : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
