namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Asks which Git LFS contents a product's repository holds, and how large each is.
/// </summary>
public sealed record FindLfs : IRequest<LfsFound>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The SHA-256 of each content asked about.</summary>
    public IReadOnlyList<string> Ids { get; init; } = [];
}
