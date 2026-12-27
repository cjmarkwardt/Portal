namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A folder to jump to while choosing one.
/// </summary>
public sealed record FolderPlace
{
    /// <summary>What it is called.</summary>
    public required string Name { get; init; }

    /// <summary>The folder.</summary>
    public required string Path { get; init; }
}
