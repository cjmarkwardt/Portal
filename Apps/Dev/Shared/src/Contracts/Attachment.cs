namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file attached to a report, comment or prompt.
/// </summary>
public sealed record Attachment
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The file name.</summary>
    public required string Name { get; init; }

    /// <summary>Bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Whether it can be previewed.</summary>
    public bool IsImage { get; init; } = false;

    /// <summary>Where to download it.</summary>
    public required string Url { get; init; }
}
