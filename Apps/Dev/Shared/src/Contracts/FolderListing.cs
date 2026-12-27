namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Folders of the server's computer, for choosing a location.
/// </summary>
public sealed record FolderListing
{
    /// <summary>The folder listed.</summary>
    public required string Path { get; init; }

    /// <summary>The folder above.</summary>
    public string? Parent { get; init; }

    /// <summary>Folder names in it.</summary>
    public IReadOnlyList<string> Folders { get; init; } = [];

    /// <summary>Free space on its drive.</summary>
    public long FreeBytes { get; init; } = 0;
}
