namespace Markwardt.Portal.Api;

/// <summary>
/// A user in the list.
/// </summary>
public sealed record UserRow
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets the names of the roles.</summary>
    public required string Roles { get; init; }

    /// <summary>Gets what the account can do.</summary>
    public required string State { get; init; }

    /// <summary>Gets a value indicating whether it is verified.</summary>
    public bool IsVerified { get; init; }
}
