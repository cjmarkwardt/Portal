namespace Markwardt.Portal;

/// <summary>
/// A portal account.
/// </summary>
internal sealed record User
{
    /// <summary>Gets the permanent identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Gets the email address the user signs in with.</summary>
    public required string Email { get; init; }

    /// <summary>Gets the name, which is empty when none was given.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Gets the password hash, or <see langword="null" /> until one is chosen.</summary>
    public string? PasswordHash { get; init; }

    /// <summary>Gets a value indicating whether the user may not sign in.</summary>
    public bool IsDisabled { get; init; }

    /// <summary>Gets a value indicating whether an administrator confirmed the account is who it says.</summary>
    public bool IsVerified { get; init; }

    /// <summary>Gets a value indicating whether the account still needs an administrator's approval.</summary>
    public bool IsPending { get; init; }

    /// <summary>Gets a value indicating whether a visitor made the account and has not yet confirmed its address.</summary>
    public bool IsUnconfirmed { get; init; }

    /// <summary>Gets a value indicating whether the user can sign in.</summary>
    public bool IsActive => !IsDisabled && PasswordHash is not null;

    /// <summary>Gets what stands for the user where the name is wanted.</summary>
    public string Display => Name.Length > 0 ? Name : Email;
}
