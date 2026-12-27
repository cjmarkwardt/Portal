namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Folders of the server's computer.
/// </summary>
public sealed record ListFolders : IRequest<FolderListing>
{
    /// <summary>The folder, or null for the home folder.</summary>
    public string? Path { get; init; }
}
