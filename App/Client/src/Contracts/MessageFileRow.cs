namespace Markwardt.Portal.Api;

/// <summary>
/// A file of a message.
/// </summary>
public sealed record MessageFileRow
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the size in bytes.</summary>
    public long Size { get; init; }

    /// <summary>Gets when it expires, once sent.</summary>
    public DateTimeOffset? Expires { get; init; }

    /// <summary>Gets a value indicating whether it can no longer be had.</summary>
    public bool Expired { get; init; }
}
