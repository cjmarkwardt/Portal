namespace Markwardt.Portal;

/// <summary>
/// One thing that was copied, as it was then, so that the copy is checked against it and only that is ever deleted.
/// </summary>
internal sealed record FileRecord
{
    /// <summary>Gets the path below the folder it was copied from.</summary>
    public required string Path { get; init; }

    /// <summary>Gets a value indicating whether it is a folder.</summary>
    public bool IsFolder { get; init; }

    /// <summary>Gets where a link leads, when it is one.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the size of a file.</summary>
    public long Size { get; init; }

    /// <summary>Gets when a file was last written, in ticks.</summary>
    public long Written { get; init; }

    /// <summary>Gets the permissions, when it is no link.</summary>
    public UnixFileMode? Mode { get; init; }

    /// <summary>Gets the SHA-256 of what was copied of a file, unless it is empty or another name of one copied before.</summary>
    public string? Hash { get; init; }
}
