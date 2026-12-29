namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A product being imported, which is not there yet.
/// </summary>
public sealed record ProductImport
{
    /// <summary>The identifier the product will have.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }
}
