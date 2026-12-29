namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Stops the import of a product, answered once it has stopped. One that has not started yet never does.
/// </summary>
public sealed record CancelImport : IRequest<Done>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
