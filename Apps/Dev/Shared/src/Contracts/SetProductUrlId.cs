namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Changes a product's URL ID, which answers its new address.
/// </summary>
public sealed record SetProductUrlId : IRequest<TextResult>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The wanted identifier, or empty for a generated one.</summary>
    public required string UrlId { get; init; }
}
