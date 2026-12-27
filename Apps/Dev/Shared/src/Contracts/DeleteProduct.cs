namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Deletes a retired product.
/// </summary>
public sealed record DeleteProduct : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
