namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Saves a suite's default engine.
/// </summary>
public sealed record SaveSuiteDefaults : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The engine, one of the server's.</summary>
    public required string EngineId { get; init; }
}
