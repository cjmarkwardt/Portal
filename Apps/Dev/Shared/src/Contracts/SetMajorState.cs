namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Retires or restores every minor line of a major line of a maintained product, all or none.
/// </summary>
public sealed record SetMajorState : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The major line.</summary>
    public required int Major { get; init; }

    /// <summary>Whether they are in use or retired.</summary>
    public required LifeState State { get; init; }
}
