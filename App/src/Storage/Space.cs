namespace Markwardt.Portal;

/// <summary>
/// A named folder of the computer that large data can be kept in.
/// </summary>
internal sealed record Space
{
    /// <summary>Gets the identifier, which the marker file in its folder holds.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the folder.</summary>
    public required string Path { get; init; }

    /// <summary>Gets a value indicating whether it was removed, and is only remembered so that a restore does not bring it back.</summary>
    public bool IsRemoved { get; init; }
}
