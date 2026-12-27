namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Folders of the server's computer.
/// </summary>
public sealed record ListFolders : IRequest<FolderListing>
{
    /// <summary>The folder, or null for the home folder of Dev's account.</summary>
    public string? Path { get; init; }

    /// <summary>Whether hidden folders are listed too.</summary>
    public bool ShowHidden { get; init; } = false;
}
