namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file's content.
/// </summary>
public sealed record FileContent
{
    /// <summary>The path.</summary>
    public required string Path { get; init; }

    /// <summary>The text, or null when it is not text.</summary>
    public string? Text { get; init; }

    /// <summary>A data URL when it is an image.</summary>
    public string? ImageUrl { get; init; }

    /// <summary>Bytes.</summary>
    public long Size { get; init; } = 0;

    /// <summary>Whether only the start is here.</summary>
    public bool IsTruncated { get; init; } = false;
}
