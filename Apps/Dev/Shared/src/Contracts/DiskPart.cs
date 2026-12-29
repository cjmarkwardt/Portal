namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What one kind of thing takes on disk.
/// </summary>
public sealed record DiskPart
{
    /// <summary>The kind, as it is shown.</summary>
    public required string Name { get; init; }

    /// <summary>The bytes it takes.</summary>
    public required long Bytes { get; init; }
}
