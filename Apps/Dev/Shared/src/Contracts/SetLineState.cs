namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Retires or restores a line of a maintained product.
/// </summary>
public sealed record SetLineState : IRequest<Done>
{
    /// <summary>The line.</summary>
    public required string LineId { get; init; }

    /// <summary>The new state.</summary>
    public required LifeState State { get; init; }
}
