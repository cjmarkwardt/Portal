namespace Markwardt.Portal.Dev.Shared;

/// <summary>Adds or changes an engine on a registered runner.</summary>
public sealed record SaveEngine : IRequest<IdResult>
{
    /// <summary>The runner.</summary>
    public required string RunnerId { get; init; }

    /// <summary>The engine.</summary>
    public required EngineInfo Engine { get; init; }
}
