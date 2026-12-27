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

    /// <summary>Whether Dev's account may see what is in it.</summary>
    public bool CanList { get; init; } = true;

    /// <summary>The folders in it.</summary>
    public IReadOnlyList<FolderEntry> Folders { get; init; } = [];

    /// <summary>Folders to jump to.</summary>
    public IReadOnlyList<FolderPlace> Places { get; init; } = [];

    /// <summary>Free space on its drive.</summary>
    public long FreeBytes { get; init; } = 0;
}
