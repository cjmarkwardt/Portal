namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The state of a product that a job has in one of its folders.
/// </summary>
public sealed record SourceState
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The product's name, which is its folder.</summary>
    public required string Name { get; init; }

    /// <summary>The line it is of.</summary>
    public required string LineId { get; init; }

    /// <summary>The commit.</summary>
    public required string Commit { get; init; }

    /// <summary>Whether the commit is what the line has, rather than what only a change or a release does.</summary>
    public bool IsMerged { get; init; } = false;
}
