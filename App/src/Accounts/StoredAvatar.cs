namespace Markwardt.Portal;

/// <summary>
/// An account's uploaded picture.
/// </summary>
internal sealed record StoredAvatar
{
    /// <summary>Gets the media type.</summary>
    public required string Type { get; init; }

    /// <summary>Gets what changes when the picture does.</summary>
    public required string Version { get; init; }

    /// <summary>Gets the picture.</summary>
    public required ReadOnlyMemory<byte> Image { get; init; }
}
