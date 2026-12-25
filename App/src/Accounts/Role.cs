namespace Markwardt.Portal;

/// <summary>
/// A named set of permissions. The administrator role passes every check and has none of its own.
/// </summary>
internal sealed record Role
{
    /// <summary>Gets the identifier of the built-in administrator role.</summary>
    public static long AdminId { get; } = 1;

    /// <summary>Gets the identifier.</summary>
    public required long Id { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets a value indicating whether this is the administrator role.</summary>
    public bool IsAdmin => Id == AdminId;
}
