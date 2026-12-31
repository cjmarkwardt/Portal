namespace Markwardt.Portal.Api;

/// <summary>
/// One account, as an administrator sees it.
/// </summary>
public sealed record UserView
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the version of the avatar, when one was uploaded.</summary>
    public string? Avatar { get; init; }

    /// <summary>Gets what the account can do.</summary>
    public required string State { get; init; }

    /// <summary>Gets a value indicating whether it is verified.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether it is disabled.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Gets a value indicating whether its address is confirmed.</summary>
    public bool IsConfirmed { get; init; }

    /// <summary>Gets the roles held.</summary>
    public required IReadOnlyList<HeldRoleView> Held { get; init; }

    /// <summary>Gets the roles there are, by the portal and each module.</summary>
    public required IReadOnlyList<RoleGroupView> Offered { get; init; }
}
