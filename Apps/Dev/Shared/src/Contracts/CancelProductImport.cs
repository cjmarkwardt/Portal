namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Stops a product being imported, or deletes one whose import failed, which then is never there.
/// </summary>
public sealed record CancelProductImport : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product being imported.</summary>
    public required string ProductId { get; init; }
}
