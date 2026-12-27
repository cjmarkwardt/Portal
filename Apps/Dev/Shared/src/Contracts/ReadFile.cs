namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file.
/// </summary>
public sealed record ReadFile : IRequest<FileContent>
{
    /// <summary>What to browse.</summary>
    public required FileTarget Target { get; init; }

    /// <summary>The file.</summary>
    public required string Path { get; init; }
}
