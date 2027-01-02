namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The content of a file that a repository keeps by pointer.
/// </summary>
public sealed record LfsFile
{
    /// <summary>The checksum of the content, which names it.</summary>
    public required string Id { get; init; }

    /// <summary>Bytes.</summary>
    public required long Size { get; init; }
}
