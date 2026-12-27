namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Deletes a product's repository, copies and images.
/// </summary>
public sealed record DeleteRepository : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
