namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A runner to download.
/// </summary>
public sealed record RunnerDownload
{
    /// <summary>linux or windows.</summary>
    public required string Platform { get; init; }

    /// <summary>Where from.</summary>
    public required string Url { get; init; }
}
