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

    /// <summary>The version a Maintained product starts at, as major and minor such as 2.3, or empty for 0.1.</summary>
    public string StartingVersion { get; init; } = "";

    /// <summary>
    /// The repository its files come from, or null for a product that starts empty. An imported product is not there
    /// until all of it is.
    /// </summary>
    public ImportSource? Import { get; init; }
}
