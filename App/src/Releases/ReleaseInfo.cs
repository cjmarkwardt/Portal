namespace Markwardt.Portal;

/// <summary>
/// A published release of a repository.
/// </summary>
internal sealed record ReleaseInfo
{
    /// <summary>Gets the version, the tag without a leading <c>v</c>.</summary>
    public required string Version { get; init; }

    /// <summary>Gets the files of the release.</summary>
    public IReadOnlyList<ReleaseAsset> Assets { get; init; } = [];
}
