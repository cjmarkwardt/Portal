namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Creates the next major line, or the next minor line of a major.
/// </summary>
public sealed record CreateLine : IRequest<IdResult>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The major to add a minor line to, or null for a new major line.</summary>
    public int? Major { get; init; }
}
