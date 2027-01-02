namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Gets what a developer may choose from for a mission of a product.
/// </summary>
public sealed record GetCycleOptions : IRequest<CycleOptions>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
