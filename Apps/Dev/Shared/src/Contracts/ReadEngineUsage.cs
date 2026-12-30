namespace Markwardt.Portal.Dev.Shared;

/// <summary>Has an engine's runner read its usage afresh.</summary>
public sealed record ReadEngineUsage : IRequest<Done>
{
    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }
}
