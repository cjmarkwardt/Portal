namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The runs of a product the viewer may see.
/// </summary>
public sealed record ListRuns : IRequest<RunList>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
