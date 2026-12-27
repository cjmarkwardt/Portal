namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// The usage windows of an engine's subscription.
/// </summary>
public sealed record GetUsage : IRequest<EngineUsage>
{
    /// <summary>The engine.</summary>
    public required EngineSpec Engine { get; init; }
}
