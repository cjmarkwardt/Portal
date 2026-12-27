namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A file given to the AI.
/// </summary>
public sealed record JobAttachment
{
    /// <summary>The file name.</summary>
    public required string Name { get; init; }

    /// <summary>Where it is on the server.</summary>
    public required string Path { get; init; }
}
