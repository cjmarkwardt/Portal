namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Moves a change to another engine.
/// </summary>
public sealed record MoveEngine : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The engine.</summary>
    public required string EngineId { get; init; }
}
