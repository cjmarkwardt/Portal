namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file or folder.
/// </summary>
public sealed record FileEntry
{
    /// <summary>The path from the root of what is browsed.</summary>
    public required string Path { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Whether it is a folder.</summary>
    public bool IsFolder { get; init; } = false;

    /// <summary>Bytes.</summary>
    public long Size { get; init; } = 0;

    /// <summary>Whether it is only on the computer the page is on, made there by a run.</summary>
    public bool IsLocal { get; init; } = false;
}
