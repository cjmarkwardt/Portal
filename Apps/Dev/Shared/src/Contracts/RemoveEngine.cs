namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes an engine.
/// </summary>
public sealed record RemoveEngine : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }
}
