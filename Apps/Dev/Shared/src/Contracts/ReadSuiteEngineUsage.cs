namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Reads anew how much of the subscription of one of a suite's engines is used, unless that was just done. Refused
/// where it cannot be read.
/// </summary>
public sealed record ReadSuiteEngineUsage : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }
}
