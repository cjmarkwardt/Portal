namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// The files of a copy.
/// </summary>
public sealed record SourceManifest
{
    /// <summary>Every file.</summary>
    public IReadOnlyList<SourceFile> Files { get; init; } = [];
}
