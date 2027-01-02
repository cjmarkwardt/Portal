namespace Markwardt.Portal.Dev.Shared;

/// <summary>Removes an engine, which takes it out of every agent.</summary>
public sealed record RemoveEngine : IRequest<Done>
{
    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }
}
