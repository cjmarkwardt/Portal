namespace Markwardt.Portal.Dev;

/// <summary>
/// A product being imported, or one whose import failed. It is kept apart from the products until it is whole, so nothing
/// reaches it before then.
/// </summary>
internal sealed record ImportData
{
    /// <summary>The identifier the product will have.</summary>
    public required string Id { get; set; }

    /// <summary>The product.</summary>
    public required NewProductData Product { get; set; }

    /// <summary>Who creates it.</summary>
    public string UserId { get; set; } = "";

    /// <summary>The address it is imported from, kept to try again with.</summary>
    public string Url { get; set; } = "";

    /// <summary>The branch imported, or empty.</summary>
    public string Branch { get; set; } = "";

    /// <summary>The user name the token goes with, or empty. The token itself is never kept.</summary>
    public string UserName { get; set; } = "";

    /// <summary>What the worker keeps the large files it fetched under, for another try at the same address.</summary>
    public string? FetchedId { get; set; }

    /// <summary>Why the import failed; null while it is under way.</summary>
    public string? Problem { get; set; }
}
