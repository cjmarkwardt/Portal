namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A file attached to what was asked of the AI, fetched like a file of the job by its identifier.
/// </summary>
public sealed record RunnerAttachment
{
    /// <summary>What the file is fetched by, in place of a checksum.</summary>
    public required string Id { get; init; }

    /// <summary>The file name.</summary>
    public required string Name { get; init; }
}
