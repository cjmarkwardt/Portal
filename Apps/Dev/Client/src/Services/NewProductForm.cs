namespace Markwardt.Portal.Dev.Client;

/// <summary>What is being filled in about a new product, apart from its name.</summary>
public sealed record NewProductForm
{
    /// <summary>The kind.</summary>
    public ProductKind Kind { get; set; } = ProductKind.Rolling;

    /// <summary>The version a Maintained product starts at, or empty.</summary>
    public string StartingVersion { get; set; } = "";

    /// <summary>The address of a repository to import, or empty.</summary>
    public string ImportUrl { get; set; } = "";

    /// <summary>The branch to import, or empty.</summary>
    public string ImportBranch { get; set; } = "";

    /// <summary>The user name of the repository, or empty.</summary>
    public string ImportUser { get; set; } = "";

    /// <summary>The access token of the repository, or empty.</summary>
    public string ImportToken { get; set; } = "";

    /// <summary>What to import, or null for a product that starts empty.</summary>
    public ImportSource? Source => string.IsNullOrWhiteSpace(ImportUrl) ? null : new() { Url = ImportUrl, Branch = ImportBranch, UserName = ImportUser, Token = ImportToken };
}
