namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Files of a folder.
/// </summary>
public sealed record ListFiles : IRequest<FileList>
{
    /// <summary>What to browse.</summary>
    public required FileTarget Target { get; init; }

    /// <summary>The folder.</summary>
    public string Path { get; init; } = "";
}
