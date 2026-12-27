namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Retires or restores a suite.
/// </summary>
public sealed record SetSuiteState : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The new state.</summary>
    public required LifeState State { get; init; }
}
