namespace Markwardt.Portal.Api;

/// <summary>
/// A Space.
/// </summary>
public sealed record SpaceRow
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the folder.</summary>
    public required string Path { get; init; }

    /// <summary>Gets a value indicating whether it can be reached.</summary>
    public bool IsReachable { get; init; }

    /// <summary>Gets the free room in bytes.</summary>
    public long? Free { get; init; }

    /// <summary>Gets the size of its drive in bytes.</summary>
    public long? Size { get; init; }

    /// <summary>Gets a value indicating whether it has less than the minimum free.</summary>
    public bool IsLow { get; init; }

    /// <summary>Gets what is assigned to it.</summary>
    public required IReadOnlyList<string> Assigned { get; init; }

    /// <summary>Gets what is kept in it.</summary>
    public required IReadOnlyList<string> Kept { get; init; }

    /// <summary>Gets a value indicating whether it can be removed.</summary>
    public bool CanRemove { get; init; }
}
