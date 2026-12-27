namespace Markwardt.Portal;

/// <summary>
/// A file of a release.
/// </summary>
internal sealed record ReleaseAsset
{
    /// <summary>Gets the file name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the name the release gives the file to be shown as.</summary>
    public string? Label { get; init; }

    /// <summary>Gets the public download address.</summary>
    public required string Url { get; init; }

    /// <summary>Gets the address of the file in the API, which works for private repositories with a token.</summary>
    public required string ApiUrl { get; init; }

    /// <summary>Gets a value indicating whether it comes from a release API rather than GitHub.</summary>
    public bool IsDirect { get; init; }

    /// <summary>Gets the token a release API asked for with its files.</summary>
    public string? Token { get; init; }

    /// <summary>Gets the size in bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Gets the SHA-256 in hexadecimal, when the release states it.</summary>
    public string? Sha256 { get; init; }
}
