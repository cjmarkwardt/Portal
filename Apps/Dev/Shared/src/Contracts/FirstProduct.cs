namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The product of a new single product suite, which shares the suite's name and URL ID.
/// </summary>
public sealed record FirstProduct
{
    /// <summary>The kind.</summary>
    public required ProductKind Kind { get; init; }

    /// <summary>The version a Maintained product starts at, as major and minor such as 2.3, or empty for 0.1.</summary>
    public string StartingVersion { get; init; } = "";

    /// <summary>The repository its files come from, or null for a product that starts empty.</summary>
    public ImportSource? Import { get; init; }
}
