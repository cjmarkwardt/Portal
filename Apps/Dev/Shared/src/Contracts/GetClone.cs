namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What it takes to clone a product with git, for whoever gets its source.
/// </summary>
public sealed record GetClone : IRequest<CloneView>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
