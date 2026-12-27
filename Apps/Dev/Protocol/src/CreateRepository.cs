namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Makes the repository of a product, with its first line.
/// </summary>
public sealed record CreateRepository : IRequest<Done>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The first line.</summary>
    public required string LineId { get; init; }
}
