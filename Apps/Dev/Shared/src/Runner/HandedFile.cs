namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file a script handed back.
/// </summary>
public sealed record HandedFile
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Its checksum.</summary>
    public required string Sha256 { get; init; }
}
