namespace Markwardt.Portal.Dev.Protocol;

/// <summary>
/// A file a run or build made.
/// </summary>
public sealed record WorkerFile
{
    /// <summary>The name in the output folder.</summary>
    public required string Name { get; init; }

    /// <summary>Bytes.</summary>
    public required long Size { get; init; }

    /// <summary>Its checksum.</summary>
    public required string Sha256 { get; init; }
}
