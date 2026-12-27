namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What Dev's account may do with a folder.
/// </summary>
public sealed record FolderCheck
{
    /// <summary>The account Dev runs as.</summary>
    public required string Account { get; init; }

    /// <summary>The commands that let the account in, run on the server's computer, or null when nothing keeps it out.</summary>
    public string? Command { get; init; }
}
