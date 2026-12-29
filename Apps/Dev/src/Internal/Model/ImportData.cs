namespace Markwardt.Portal.Dev;

/// <summary>A product being imported. It is kept apart from the products until it is whole, so nothing reaches it before then.</summary>
internal sealed record ImportData
{
    /// <summary>The identifier the product will have.</summary>
    public required string Id { get; set; }

    /// <summary>The product.</summary>
    public required NewProductData Product { get; set; }

    /// <summary>Who creates it.</summary>
    public string UserId { get; set; } = "";
}
