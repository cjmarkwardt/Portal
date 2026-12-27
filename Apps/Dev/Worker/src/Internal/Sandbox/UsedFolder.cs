namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// A product a job only reads.
/// </summary>
internal sealed record UsedFolder
{
    /// <summary>Its name, which is its folder.</summary>
    public required string Name { get; init; }

    /// <summary>The folder of the machine with its files.</summary>
    public required string Folder { get; init; }
}
