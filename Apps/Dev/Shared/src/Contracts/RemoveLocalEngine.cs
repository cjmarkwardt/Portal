namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Removes a local engine of the viewer, from its runner and every suite.
/// </summary>
public sealed record RemoveLocalEngine : IRequest<Done>
{
    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }
}
