namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A file of a product and where the suite keeps its content.
/// </summary>
public sealed record StoredSource
{
    /// <summary>The file.</summary>
    public required SourceFile File { get; init; }

    /// <summary>The product whose repository holds the content.</summary>
    public required string ProductId { get; init; }

    /// <summary>The git blob, or the Git LFS object, with the content.</summary>
    public required string Object { get; init; }

    /// <summary>Whether it is a Git LFS object.</summary>
    public bool IsLfs { get; init; } = false;
}
