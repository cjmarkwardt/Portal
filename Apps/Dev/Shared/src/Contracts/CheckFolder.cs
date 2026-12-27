namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Whether Dev's account is kept out of a folder.
/// </summary>
public sealed record CheckFolder : IRequest<FolderCheck>
{
    /// <summary>The folder.</summary>
    public required string Path { get; init; }

    /// <summary>Whether Dev is to store things in it, rather than only read it.</summary>
    public bool Writes { get; init; } = true;
}
