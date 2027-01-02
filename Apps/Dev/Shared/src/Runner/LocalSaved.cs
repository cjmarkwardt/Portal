namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file copied into the downloads folder.
/// </summary>
public sealed record LocalSaved
{
    /// <summary>The name it has there, which is another where the folder had one of its own.</summary>
    public required string Name { get; init; }
}
