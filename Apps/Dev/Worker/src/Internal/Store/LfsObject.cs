namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The content a Git LFS pointer stands for.
/// </summary>
internal sealed record LfsObject
{
    /// <summary>The SHA-256 of the content.</summary>
    public required string Id { get; init; }

    /// <summary>Its size in bytes.</summary>
    public required long Size { get; init; }
}
