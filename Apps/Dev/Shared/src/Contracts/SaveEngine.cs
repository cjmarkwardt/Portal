namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or changes an engine.
/// </summary>
public sealed record SaveEngine : IRequest<IdResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The engine; an empty identifier adds one.</summary>
    public required EngineInfo Engine { get; init; }
}
