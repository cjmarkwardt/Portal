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
}
