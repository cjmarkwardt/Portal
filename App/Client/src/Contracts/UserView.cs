namespace Markwardt.Portal.Api;

/// <summary>
/// One user.
/// </summary>
public sealed record UserView
{
    /// <summary>Gets the identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the email.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets what the account can do.</summary>
    public required string State { get; init; }

    /// <summary>Gets a value indicating whether it is verified.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether it waits for approval.</summary>
    public bool IsPending { get; init; }

    /// <summary>Gets a value indicating whether it is disabled.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Gets a value indicating whether a password was chosen.</summary>
    public bool HasPassword { get; init; }

    /// <summary>Gets the roles held.</summary>
    public required IReadOnlyList<long> Roles { get; init; }

    /// <summary>Gets every role.</summary>
    public required IReadOnlyList<RoleView> AllRoles { get; init; }
}
