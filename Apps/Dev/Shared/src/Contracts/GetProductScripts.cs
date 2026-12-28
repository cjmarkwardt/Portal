namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The scripts a product's actions can run: a question for the worker, so asked apart from the product's page.
/// </summary>
public sealed record GetProductScripts : IRequest<ProductScripts>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
