namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file of a release.
/// </summary>
public sealed record ReleaseFile
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Its checksum in hexadecimal.</summary>
    public required string Sha256 { get; init; }

    /// <summary>Where to download it.</summary>
    public required string Url { get; init; }
}
