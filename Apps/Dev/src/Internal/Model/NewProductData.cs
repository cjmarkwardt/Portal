namespace Markwardt.Portal.Dev;

/// <summary>A product that is about to be made.</summary>
internal sealed record NewProductData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The folder its files are in.</summary>
    public string Folder { get; set; } = "";

    /// <summary>The kind.</summary>
    public ProductKind Kind { get; set; }

    /// <summary>What the product's address names it by.</summary>
    public string UrlId { get; set; } = "";

    /// <summary>Its first line.</summary>
    public string LineId { get; set; } = "";

    /// <summary>The major version a Maintained product starts at.</summary>
    public int Major { get; set; }

    /// <summary>The minor version a Maintained product starts at.</summary>
    public int Minor { get; set; } = 1;
}
