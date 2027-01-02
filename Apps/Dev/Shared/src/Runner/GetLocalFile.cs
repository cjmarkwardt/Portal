namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Reads a file that runs of a change left on the runner's computer.
/// </summary>
public sealed record GetLocalFile : IRequest<FileContent>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The file within the change's product.</summary>
    public required string Path { get; init; }
}
