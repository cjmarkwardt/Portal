namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Tracks a suite, which lists it under Tracked, or takes it off until the next visit.
/// </summary>
public sealed record SetSuiteTracked : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>Whether to track.</summary>
    public required bool Tracked { get; init; }
}
