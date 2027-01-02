namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Copies a file that runs of a change left on the runner's computer into its user's downloads.
/// </summary>
public sealed record LocalSaveFile : IRequest<LocalSaved>
{
    /// <summary>The change.</summary>
    public required string ChangeId { get; init; }

    /// <summary>The file within the change's product.</summary>
    public required string Path { get; init; }
}
