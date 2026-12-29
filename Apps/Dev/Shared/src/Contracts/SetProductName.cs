namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Renames a product. Its folder name, URL ID and everything else stay.
/// </summary>
public sealed record SetProductName : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The new name.</summary>
    public required string Name { get; init; }
}
