namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file an action handed back.
/// </summary>
public sealed record RunFile
{
    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Where to download it.</summary>
    public required string Url { get; init; }
}
