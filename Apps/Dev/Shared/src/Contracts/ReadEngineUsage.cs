namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Reads anew how much of the subscription of a change's engine is used, unless that was just done.
/// </summary>
public sealed record ReadEngineUsage : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }
}
