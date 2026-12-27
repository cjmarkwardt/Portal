namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A product as a job sees it.
/// </summary>
public sealed record ProductSource
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>Its name, which is its folder name in the job's copy.</summary>
    public required string Name { get; init; }

    /// <summary>The line whose newest state is read, unless Commit is set.</summary>
    public required string LineId { get; init; }

    /// <summary>A commit to read instead.</summary>
    public string? Commit { get; init; }

    /// <summary>A folder on the server with a release's files, to use instead of the source.</summary>
    public string? ReleaseFolder { get; init; }
}
