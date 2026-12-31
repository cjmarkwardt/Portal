namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A user as shown beside what they did.
/// </summary>
public sealed record Person
{
    /// <summary>The portal user's identifier, empty for Dev itself.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Whether verified.</summary>
    public bool IsVerified { get; init; } = false;

    /// <summary>Their role in the product or suite being shown, or <see cref="Role.None" /> where they have none.</summary>
    public Role Role { get; init; }

    /// <summary>The version of their picture, or null for initials.</summary>
    public string? Avatar { get; init; }
}
