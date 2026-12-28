namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The scripts of a product.
/// </summary>
public sealed record ProductScripts
{
    /// <summary>Their paths in the product, empty while the worker does not answer.</summary>
    public IReadOnlyList<string> Paths { get; init; } = [];
}
