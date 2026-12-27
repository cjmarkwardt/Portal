namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A folder in a listed one.
/// </summary>
public sealed record FolderEntry
{
    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>When it was last changed.</summary>
    public required DateTimeOffset Modified { get; init; }

    /// <summary>Whether Dev's account may not open it.</summary>
    public bool IsLocked { get; init; } = false;
}
