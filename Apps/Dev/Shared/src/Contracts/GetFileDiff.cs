namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What a change altered in one file.
/// </summary>
public sealed record GetFileDiff : IRequest<FileDiff>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The file.</summary>
    public required string Path { get; init; }
}
