namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Pauses a change's work.
/// </summary>
public sealed record PauseWork : IRequest<Done>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>Soft or hard.</summary>
    public required PauseMode Mode { get; init; }
}
