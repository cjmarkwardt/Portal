namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A token for downloading a product's releases.
/// </summary>
public sealed record DownloadToken
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>What it is for.</summary>
    public required string Name { get; init; }

    /// <summary>When.</summary>
    public required DateTimeOffset Created { get; init; }
}
