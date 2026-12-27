namespace Markwardt.Portal.Dev;

/// <summary>A file of a release as the public API gives it.</summary>
internal sealed record PublishedFile
{
    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>Its size.</summary>
    public required long Size { get; init; }

    /// <summary>Its checksum.</summary>
    public required string Sha256 { get; init; }

    /// <summary>Where it is downloaded from.</summary>
    public required string Url { get; init; }
}
