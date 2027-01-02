namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// Finds which Git LFS objects a product's repository has.
/// </summary>
public sealed record FindLfs : IRequest<LfsFound>
{
    /// <summary>The suite.</summary>
    public required SuiteRef Suite { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The objects' identifiers.</summary>
    public IReadOnlyList<string> Ids { get; init; } = [];

    /// <summary>The commits one of which must name an object for it to be found, or null for any the repository has.</summary>
    public IReadOnlyList<string>? NamedBy { get; init; }
}
