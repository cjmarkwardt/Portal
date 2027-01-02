namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or edits a mission.
/// </summary>
public sealed record SaveCycle : IRequest<IdResult>
{
    /// <summary>The mission; an empty identifier adds one.</summary>
    public required CycleInfo Cycle { get; init; }

    /// <summary>For a new one, what is said to its planner first, or empty for nothing.</summary>
    public string Message { get; init; } = "";
}
