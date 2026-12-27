namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or edits a change cycle.
/// </summary>
public sealed record SaveCycle : IRequest<IdResult>
{
    /// <summary>The cycle; an empty identifier adds one.</summary>
    public required CycleInfo Cycle { get; init; }
}
