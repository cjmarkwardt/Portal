namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds or changes a local engine of the viewer.
/// </summary>
public sealed record SaveLocalEngine : IRequest<IdResult>
{
    /// <summary>The registered runner it is on.</summary>
    public required string RunnerId { get; init; }

    /// <summary>The engine; an empty identifier adds one.</summary>
    public required EngineInfo Engine { get; init; }
}
