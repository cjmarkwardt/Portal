namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Adds a product.
/// </summary>
public sealed record CreateProduct : IRequest<IdResult>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>The identifier for its address, or empty for a generated one.</summary>
    public string UrlId { get; init; } = "";

    /// <summary>The kind.</summary>
    public required ProductKind Kind { get; init; }
}
