namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The lines a problem seen in a version may belong to.
/// </summary>
public sealed record SuggestLines : IRequest<LineList>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The version.</summary>
    public required string Version { get; init; }
}
