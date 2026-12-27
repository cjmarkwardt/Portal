namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Retires or restores a product.
/// </summary>
public sealed record SetProductState : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The new state.</summary>
    public required LifeState State { get; init; }
}
