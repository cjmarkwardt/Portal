namespace Markwardt.Portal.Dev.Shared;

/// <summary>Gets what a product's git address shows in a browser.</summary>
public sealed record GetFront : IRequest<FrontView>
{
    /// <summary>Gets the product.</summary>
    public required string ProductId { get; init; }
}
