namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A product's page.
/// </summary>
public sealed record GetProduct : IRequest<ProductView>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
