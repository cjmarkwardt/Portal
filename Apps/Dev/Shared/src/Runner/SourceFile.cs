namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file of a copy.
/// </summary>
public sealed record SourceFile
{
    /// <summary>The product's name, which is its folder.</summary>
    public required string Product { get; init; }

    /// <summary>The path in the product.</summary>
    public required string Path { get; init; }

    /// <summary>The content's checksum.</summary>
    public required string Sha256 { get; init; }

    /// <summary>Bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Whether it may be run.</summary>
    public bool IsExecutable { get; init; } = false;
}
